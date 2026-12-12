using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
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

    [MenuItem("Tools/Forest/Проверить систему связи")]
    public static void Run()
    {
        var phone=Resources.Load<OperatorConsole>("OperatorConsole");
        Check(phone && phone.handset && phone.quality && phone.map,"prefab references");
        Check(phone.map.width==3500 && phone.map.height==3000,"map resolution");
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
