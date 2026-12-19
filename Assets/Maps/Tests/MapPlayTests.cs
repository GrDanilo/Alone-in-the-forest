#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class MapPlayTests
{
    // Tests have an asmdef. Query the predefined game assembly by name.
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Public|BindingFlags.Static;
    static Type Game(string name)=>Type.GetType("Forest."+name+", Assembly-CSharp",true);
    static object Find(string name)=>UnityEngine.Object.FindFirstObjectByType(Game(name));
    static object Get(object obj,string field)=>obj.GetType().GetField(field,Flags).GetValue(obj);
    static void Set(object obj,string field,object value)=>obj.GetType().GetField(field,Flags).SetValue(obj,value);
    static object Call(object obj,string method,params object[] args)=>obj.GetType().GetMethod(method,Flags).Invoke(obj,args);

    [UnityTest,Timeout(120000)]
    public IEnumerator EditAndTrain()
    {
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        Call(Find("Phone.OperatorConsole"),"OpenDesk",true);
        var desk=Find("Maps.MapDesk");
        var doc=Get(desk,"draft");
        Call(doc,"Allocate",10f,0);
        Call(desk,"Edit",doc,true);
        yield return null;
        var brush=Get(desk,"brush");
        var history=Get(desk,"history");
        var point=new Vector3(250,10,250);
        void Stroke(string tool)
        {
            Set(brush,"tool",Enum.Parse(Game("Maps.Tool"),tool));
            Call(brush,"Begin",point);
            Call(brush,"Apply",point,.25f,false);
            Assert.IsTrue((bool)Call(brush,"End",history),tool);
        }
        var heights=(float[,])Get(doc,"heights");
        Stroke("Raise");
        Assert.Greater(heights[256,256],.125f);
        Call(desk,"Undo",false);
        Assert.AreEqual(.125f,heights[256,256]);
        Call(desk,"Undo",true);
        Assert.Greater(heights[256,256],.125f);
        Set(brush,"soil",2);
        Stroke("Paint");
        Assert.Greater(((float[,,])Get(doc,"paint"))[255,255,2],0);
        Stroke("Grass");
        Stroke("Forest");
        Stroke("ClearTrees");
        Call(desk,"Undo",false);
        foreach(var name in new[]{"Start","Exit","Signal"})
        {
            var marker=Activator.CreateInstance(Game("Maps.Marker"));
            Set(marker,"kind",Enum.Parse(Game("Maps.Kind"),name));
            Set(marker,"x",name=="Exit"?120f:65f);
            Set(marker,"z",90f);
            if(name=="Signal") Set(marker,"offset",-2f);
            Set(marker,"size",Vector3.one*12);
            Call(desk,"Add",marker);
        }
        yield return null;
        var chart=Game("Maps.Pictures").GetMethod("Capture",Flags).Invoke(null,new[]{Get(desk,"view"),Get(desk,"world"),true});
        var pixels=(byte[])Get(chart,"rgb");
        Assert.IsTrue(pixels.Where((_,i)=>i%3000==0).Distinct().Take(8).Count()==8,"chart detail");
        Call(desk,"SetChart",chart);
        Call(desk,"Props",false);
        var actions=(IList)Get(desk,"buttons");
        void Click(int index)
        {
            ((Action)Get(actions[index],"Item3"))();
        }
        Click(actions.Count-3); // Start dragging the last slider in Properties.
        ((Action<float>)Get(desk,"drag"))(.37f);
        Set(desk,"drag",null);
        Assert.AreEqual(100,Get(doc,"phoneCharge"),"only a preview");
        Click(actions.Count-1);
        Assert.AreEqual(37,Get(doc,"phoneCharge"));
        Call(desk,"Undo",false);
        Assert.AreEqual(100,Get(doc,"phoneCharge"));
        Call(desk,"Undo",true);
        Assert.AreEqual(37,Get(doc,"phoneCharge"));
        Assert.IsEmpty((IList)Call(doc,"Issues"));
        Call(desk,"Launch",doc);
        for(int i=0;i<600 && !SceneManager.GetActiveScene().name.Equals("CustomMap");i++) yield return null;
        yield return null;
        yield return null;
        Assert.AreEqual("CustomMap",SceneManager.GetActiveScene().name);
        Assert.IsNotNull(Find("Maps.Training"));
        double Charge()
        {
            var battery=Find("Phone.PhoneBattery");
            return (double)battery.GetType().GetProperty("Charge").GetValue(battery);
        }
        Assert.AreEqual(37d,Charge(),"custom phone");
        Assert.IsNotNull(Find("Phone.PhoneController"));
        Assert.IsNotNull(Find("Phone.SignalZone"));
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        var radio=Find("Phone.PhoneSignalReceiver");
        int Strength()=>(int)radio.GetType().GetProperty("Strength").GetValue(radio);
        Assert.AreEqual(0,Strength(),"handset in zone");
        ((Component)Find("Phone.SignalZone")).transform.position+=Vector3.right*50;
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        Assert.AreEqual(5,Strength(),"handset outside zone");
        var terrain=Terrain.activeTerrain;
        var tree=terrain.terrainData.GetTreeInstance(0);
        var trunk=Vector3.Scale(terrain.terrainData.size,tree.position);
        trunk.y=terrain.SampleHeight(trunk)+.8f;
        Assert.IsTrue(Physics.CheckSphere(trunk,.12f,~0,QueryTriggerInteraction.Ignore),"trunk collision");
        Assert.AreEqual(2048,((Texture)Get(Find("Phone.OperatorConsole"),"map")).width);
        var rig=GameObject.FindWithTag("Player");
        Assert.IsNotNull(rig);
        Assert.Less(Mathf.Abs(rig.transform.position.x-65),2);
        Assert.Less(Mathf.Abs(rig.transform.position.z-90),2);
        var player=rig.GetComponent<Collider>();
        Assert.IsNotNull(player);
        var controller=rig.GetComponent<CharacterController>();
        controller.enabled=false;
        rig.transform.position=new Vector3(120,10.15f,90);
        controller.enabled=true;
        controller.Move(Vector3.down*.1f);
        yield return new WaitForFixedUpdate();
        yield return null;
        yield return null;
        Assert.AreEqual("WinScene",SceneManager.GetActiveScene().name);
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        Assert.AreSame(doc,Get(Find("Maps.MapDesk"),"map"));
        Set(doc,"phoneCharge",0);
        Call(Find("Maps.MapDesk"),"Launch",doc);
        for(int i=0;i<600 && !SceneManager.GetActiveScene().name.Equals("CustomMap");i++) yield return null;
        yield return null;
        Assert.AreEqual(0d,Charge());
        Assert.IsFalse(((Canvas)Get(Find("Phone.PhoneController"),"display")).enabled);
        GameObject.FindWithTag("Player").transform.position=new Vector3(-1,10.15f,90);
        yield return new WaitForFixedUpdate();
        yield return null;
        yield return null;
        Assert.AreEqual("DeathScene",SceneManager.GetActiveScene().name);
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        Assert.AreSame(doc,Get(Find("Maps.MapDesk"),"map"));
        Call(Find("Maps.MapDesk"),"Leave");
        yield return null;
        foreach(var name in new[]{"SampleScene","TestMap"})
        {
            yield return SceneManager.LoadSceneAsync(name);
            yield return null;
            Assert.IsNotNull(Find("Phone.PhoneController"),name);
            Assert.AreEqual(100d,Charge(),name);
            Assert.IsNull(Find("Maps.Training"),name);
            Assert.AreEqual(3000,((Texture)Get(Find("Phone.OperatorConsole"),"map")).width,name);
        }
        var settings=InputSystem.settings;
        var routing=settings.editorInputBehaviorInPlayMode;
        var background=settings.backgroundBehavior;
        Keyboard keyboard=null;
        try
        {
            // A batch-mode editor has no focused Game view.
            settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard=InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            keyboard.MakeCurrent();
            // Start edge tracking on the new device before injecting the first key.
            Assert.IsFalse(keyboard.f2Key.wasPressedThisFrame);
            using(StateEvent.From(keyboard,out var input))
            {
                keyboard.f2Key.WriteValueIntoEvent(1f,input);
                InputSystem.QueueEvent(input);
            }
            InputSystem.Update();
            Assert.IsTrue(keyboard.f2Key.isPressed,$"Input System F2, enabled={keyboard.enabled}, raw={keyboard.f2Key.ReadValue()}");
            Assert.AreSame(keyboard,Keyboard.current);
            Assert.IsTrue(keyboard.f2Key.wasPressedThisFrame,"F2 edge");
            var console=Find("Phone.OperatorConsole");
            Assert.IsFalse((bool)Get(console,"loading"),"already loading");
            Call(console,"Update");
            Assert.IsTrue((bool)Get(console,"loading"),"return requested");
            for(int i=0;i<180 && SceneManager.GetActiveScene().name!="Menu";i++) yield return null;
            Assert.AreEqual("Menu",SceneManager.GetActiveScene().name,"F2 from TestMap");
            yield return null;
            Call(Find("Phone.OperatorConsole"),"OpenDesk",true);
            var fresh=Find("Maps.MapDesk");
            Call(fresh,"Change");
            Call(fresh,"Library",new object[]{null});
            Assert.AreEqual("",Get(fresh,"note"),"stale unsaved notice");
            Call(fresh,"Leave");
        }
        finally
        {
            if(keyboard!=null) InputSystem.RemoveDevice(keyboard);
            settings.backgroundBehavior=background;
            settings.editorInputBehaviorInPlayMode=routing;
        }
    }
}
#endif
