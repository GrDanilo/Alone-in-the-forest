using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Forest.Phone;
using System.Linq;
using System.Reflection;

public static class PhoneChecks
{
    static void Check(bool success,string label)
    {
        if(!success) throw new Exception(label);
        Debug.Log("PASS "+label);
    }
    static void Invoke(object instance,string method,params object[] args) =>
        instance.GetType().GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(instance,args);

    static void CheckVoice(SignalQuality settings)
    {
        var processor=new VoiceProcessor();
        var input=new short[480];
        var output=new float[480];
        var random=new System.Random(35);
        double Measure(float amplitude, int humHz=0)
        {
            double sum=0;
            for(int block=0;block<75;block++)
            {
                for(int i=0;i<input.Length;i++)
                {
                    var speech=amplitude*Math.Sin(2*Math.PI*800*i/48000);
                    var background=humHz==0 ? .005*(2*random.NextDouble()-1) :
                        .01*Math.Sin(2*Math.PI*humHz*(block*480+i)/48000);
                    input[i]=(short)(32767*(speech+background));
                }
                processor.Process(input,output,settings.voiceGain);
                if(block>=50) foreach(float x in output) sum+=x*x;
            }
            return Math.Sqrt(sum/(25*480));
        }
        Check(Measure(0)<.0001,"voice quiet background");
        var gain=Measure(.04f)*Math.Sqrt(2)/.04;
        Check(Math.Abs(gain-settings.voiceGain)<.1*settings.voiceGain,"voice gain "+gain);
        Check(Measure(0)<.0001,"voice pause after speech");
        Check(Measure(0,50)<.0001 && Measure(0,60)<.0001,"voice low frequency hum");
        Measure(.85f);
        Check(output.All(x=>Math.Abs(x)<1),"voice limiter");
        processor.Reset();
        Array.Clear(input,0,input.Length);
        processor.Process(input,output,settings.voiceGain);
        Check(output.All(x=>x==0),"voice reset");
    }

    static void CheckForestGrips()
    {
        var scene=EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");
        try
        {
            var rigs=scene.GetRootGameObjects()
                .SelectMany(root=>root.GetComponentsInChildren<Camera>(true))
                .Where(camera=>camera.CompareTag("MainCamera")).ToArray();
            Check(rigs.Length==5,"forest spawn cameras");
            foreach(var camera in rigs)
            foreach(var side in new[]{"Left Controller","Right Controller"})
            {
                var controller=camera.transform.parent.Find(side);
                var hand=controller ? controller.GetComponentInChildren<NearFarInteractor>(true) : null;
                Check(hand && hand.gameObject.activeSelf && hand.enabled && hand.enableNearCasting &&
                    hand.nearInteractionCaster is Behaviour near && near.enabled &&
                    hand.farInteractionCaster is Behaviour far && far.enabled &&
                    hand.interactionAttachController is Behaviour attach && attach.enabled,
                    $"forest grab {camera.transform.root.name} / {side} at {camera.transform.position}");
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [MenuItem("Tools/Forest/Проверить систему связи")]
    public static void Run()
    {
        var phone=Resources.Load<OperatorConsole>("OperatorConsole");
        Check(phone && phone.handset && phone.quality && phone.map,"prefab references");
        CheckVoice(phone.quality);
        CheckForestGrips();
        var grab=phone.handset.GetComponent<PhoneGrab>();
        Check(grab && grab.leftGrip && grab.rightGrip && grab.leftGrip!=grab.rightGrip,"two grips");
        Check(grab.movementType==UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable.MovementType.Instantaneous &&
            grab.GetComponent<Rigidbody>().interpolation==RigidbodyInterpolation.None && !grab.smoothPosition &&
            !grab.smoothRotation && grab.attachEaseInTime==0,"handset follows the hand before rendering");
        Check(phone.map.width==3000 && phone.map.height==3000,"map resolution");
        var spot=phone.handset.flashlight;
        Check(spot && !spot.enabled && spot.type==LightType.Spot &&
            spot.lightmapBakeType==LightmapBakeType.Realtime && spot.shadows==LightShadows.Soft,
            "realtime flashlight with soft shadows");
        Check(EditorBuildSettings.scenes[0].path=="Assets/Scenes/Menu.unity","menu first");
        var temp=new GameObject("Phone checks");
        var a=new GameObject("Test zone A");
        var b=new GameObject("Test zone B");
        try
        {
            var battery=temp.AddComponent<PhoneBattery>();
            Invoke(battery,"Awake");
            battery.Drain(180,false,false);
            Check(battery.Charge==100,"idle");
            battery.Drain(30,true,false);
            Check(battery.Charge==99.5,"half minute");
            battery.Drain(60,true,true);
            Check(battery.Charge==97.5,"simultaneous drain");
            battery.Drain(60,false,true);
            Check(battery.Charge==96.5,"light only");
            battery.Drain(9999,true,true);
            Check(battery.Charge==0,"exhaustion");
            var receiver=temp.AddComponent<PhoneSignalReceiver>();
            var ca=a.AddComponent<BoxCollider>(); ca.isTrigger=true;
            var cb=b.AddComponent<BoxCollider>(); cb.isTrigger=true;
            var za=a.AddComponent<SignalZone>(); za.strength=0;
            var zb=b.AddComponent<SignalZone>(); zb.strength=3;
            Invoke(receiver,"OnTriggerEnter",ca);
            Invoke(receiver,"OnTriggerEnter",cb);
            Invoke(receiver,"FixedUpdate");
            Check(receiver.Strength==0,"worst signal");
            zb.priority=1;
            Invoke(receiver,"FixedUpdate");
            Check(receiver.Strength==3,"priority");
            Invoke(receiver,"OnTriggerExit",cb);
            Invoke(receiver,"FixedUpdate");
            Check(receiver.Strength==0,"restore zone");
            ca.enabled=false;
            Invoke(receiver,"FixedUpdate");
            Check(receiver.Strength==5,"restore default");
            var radio=new RadioFilter(42);
            double previous=-1;
            for(int i=0;i<6;i++)
            {
                var profile=phone.quality.profiles[i];
                double sum=0;
                for(int s=0;s<480000;s++) sum+=radio.Process(.5f,i,profile);
                Check(sum>previous && (i!=0 || sum==0) && (i!=5 || sum==240000),"radio "+i+" mean "+sum/480000);
                previous=sum;
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temp);
            UnityEngine.Object.DestroyImmediate(a);
            UnityEngine.Object.DestroyImmediate(b);
        }
    }
}
