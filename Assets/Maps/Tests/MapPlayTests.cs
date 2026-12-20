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
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using System.IO;

public sealed class MapPlayTests
{
    // Tests have an asmdef. Query the predefined game assembly by name.
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Public|BindingFlags.Static;
    static Type Game(string name)=>Type.GetType("Forest."+name+", Assembly-CSharp",true);
    static object Find(string name)=>UnityEngine.Object.FindFirstObjectByType(Game(name));
    static object Get(object obj,string field)=>obj.GetType().GetField(field,Flags).GetValue(obj);
    static void Set(object obj,string field,object value)=>obj.GetType().GetField(field,Flags).SetValue(obj,value);
    static object Call(object obj,string method,params object[] args)=>obj.GetType().GetMethod(method,Flags).Invoke(obj,args);

    static void CheckCheats()
    {
        var console=Find("Phone.OperatorConsole");
        var phone=Find("Phone.PhoneController");
        var panel=(RectTransform)Get(console,"cheats");
        var head=Camera.main.transform;
        var movement=Get(console,"movement");
        var sun=(Light)Get(console,"sun");
        Assert.IsNotNull(movement);
        Assert.IsTrue(sun);
        float Speed()=>(float)movement.GetType().GetProperty("moveSpeed").GetValue(movement);
        bool CanUndo()=>(bool)phone.GetType().GetProperty("CanUndoReturn",Flags).GetValue(phone);
        var baseline=Speed();
        var intensity=sun.intensity;
        var color=sun.color;
        var rotation=sun.transform.rotation;
        bool fog=RenderSettings.fog;
        Assert.IsFalse(panel.gameObject.activeSelf);
        Assert.IsFalse((bool)Get(console,"mark"));
        Assert.IsNull(Get(console,"observer"));
        Call(console,"TogglePanel");
        Assert.IsTrue(panel.gameObject.activeSelf);
        Call(console,"SetSpeed",7);
        Assert.AreEqual(baseline*2,Speed());
        Call(console,"SetSpeed",0);
        Assert.AreEqual(baseline*.25f,Speed());
        Call(console,"SetSun",true);
        Assert.Greater(sun.intensity,intensity);
        Assert.Less(Vector3.Angle(Vector3.down,sun.transform.forward),.1f);
        Call(console,"SetMarker",true);
        Call(console,"LateUpdate");
        var mark=(RectTransform)Get(console,"playerMark");
        Assert.IsTrue(mark.gameObject.activeInHierarchy);
        if(Get(console,"world")!=null)
        {
            var terrain=Terrain.activeTerrain;
            Vector3 p=terrain.transform.InverseTransformPoint(head.position);
            Assert.AreEqual(p.x/terrain.terrainData.size.x,mark.anchorMin.x,.001f);
            Assert.AreEqual(p.z/terrain.terrainData.size.z,mark.anchorMin.y,.001f);
            var uv=mark.anchorMin;
            Call(console,"Scale",2f,Vector2.zero);
            Call(console,"LateUpdate");
            Assert.AreEqual(uv,mark.anchorMin);
        }
        void View(string mode)=>Call(console,"SwitchView",Enum.Parse(Get(console,"mode").GetType(),mode));
        Vector3 start=head.position;
        View("Flight");
        var eye=(Camera)Get(console,"observer");
        Assert.IsFalse(mark.gameObject.activeInHierarchy);
        Assert.AreEqual(0,eye.cullingMask & (1<<30));
        Assert.IsTrue(eye.targetTexture);
        Assert.IsFalse(eye.GetComponent<AudioListener>());
        eye.transform.position+=Vector3.up*5;
        Assert.AreEqual(start,head.position);
        View("FirstPerson");
        Call(console,"LateUpdate");
        Assert.AreEqual(start,eye.transform.position);
        Assert.Less(Quaternion.Angle(head.rotation,eye.transform.rotation),.1f);
        var body=((Component)phone).GetComponent<Rigidbody>();
        Set(phone,"docked",false);
        var oldPlace=start+Vector3.right*3;
        body.isKinematic=false;
        body.transform.position=oldPlace;
        Physics.SyncTransforms();
        Assert.Less(Vector3.Distance(body.position,oldPlace),.01f,"dropped handset");
        Call(console,"ReturnHandset");
        Assert.IsTrue(CanUndo() && body.isKinematic);
        Call(console,"ResetCheats");
        Assert.IsFalse(CanUndo());
        Physics.SyncTransforms();
        Assert.Less(Vector3.Distance(body.position,oldPlace),.01f,"restored handset");
        Call(phone,"ReturnPhone");
        Assert.IsFalse(mark.gameObject.activeSelf);
        Assert.IsTrue(((RectTransform)Get(console,"chart")).gameObject.activeSelf);
        Assert.IsNull(Get(console,"observer"));
        Assert.IsNull(Get(console,"frame"));
        Assert.AreEqual(baseline,Speed());
        Assert.AreEqual(intensity,sun.intensity);
        Assert.AreEqual(color,sun.color);
        Assert.AreEqual(fog,RenderSettings.fog);
        Assert.Less(Quaternion.Angle(rotation,sun.transform.rotation),.1f);
        Call(console,"TogglePanel");
    }

    [UnityTest,Timeout(120000)]
    public IEnumerator TrackRoute()
    {
        yield return SceneManager.LoadSceneAsync("TestMap");
        yield return null;
        var console=Find("Phone.OperatorConsole");
        var head=Camera.main.transform;
        var path=Path.Combine(Application.temporaryCachePath,"Маршрут "+Guid.NewGuid()+".csv");
        string Coordinates(Vector3 p)=>FormattableString.Invariant($"{p.x:F2},{p.y:F2},{p.z:F2}");
        try
        {
            Call(console,"StartTrack",new object[]{null});
            Assert.IsFalse(File.Exists(path));
            Call(console,"StartTrack",path);
            var track=(Component)Get(console,"track");
            Assert.AreSame(head,track.transform);
            string start=Coordinates(head.position);
            Call(console,"SwitchView",Enum.Parse(Get(console,"mode").GetType(),"Flight"));
            ((Camera)Get(console,"observer")).transform.position+=Vector3.up*100;
            GameObject.FindWithTag("Player").transform.position+=Vector3.forward*3;
            string moved=Coordinates(head.position);
            Assert.AreNotEqual(start,moved);
            Set(track,"started",Time.realtimeSinceStartupAsDouble-10);
            Call(track,"LateUpdate");
            Set(track,"started",Time.realtimeSinceStartupAsDouble-12);
            Call(console,"ToggleRecording");
            var lines=File.ReadAllLines(path);
            Assert.AreEqual(4,lines.Length);
            Assert.AreEqual("Секунда,координата x,координата y,координата z",lines[0]);
            Assert.AreEqual("0.00,"+start,lines[1]);
            StringAssert.EndsWith(","+moved,lines[2]);
            StringAssert.EndsWith(","+moved,lines[3]);
            Assert.IsFalse(((Component)Get(console,"recordBadge")).gameObject.activeSelf);
            Call(console,"StartTrack",path);
            Call(console,"ResetCheats");
            using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
            Call(console,"StartTrack",path);
            yield return null;
            yield return SceneManager.LoadSceneAsync("Menu");
            using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
        }
        finally
        {
            if((UnityEngine.Object)console && (UnityEngine.Object)Get(console,"track"))
                Call(Get(console,"track"),"StopRecording");
            File.Delete(path);
        }
    }

    [UnityTest,Timeout(120000)]
    public IEnumerator HandsetFollowsBothHands()
    {
        yield return SceneManager.LoadSceneAsync("TestMap");
        yield return null;
        var grab=(XRGrabInteractable)Find("Phone.PhoneGrab");
        Assert.AreEqual(XRBaseInteractable.MovementType.Instantaneous,grab.movementType);
        var body=grab.GetComponent<Rigidbody>();
        Assert.AreEqual(RigidbodyInterpolation.None,body.interpolation);
        var rig=GameObject.FindWithTag("Player").transform;
        foreach(string side in new[]{"Left Controller","Right Controller"})
        {
            var hand=Camera.main.transform.parent.Find(side).GetComponentInChildren<NearFarInteractor>();
            var manager=grab.interactionManager;
            manager.SelectEnter((IXRSelectInteractor)hand,grab);
            Assert.IsTrue(grab.isSelected,side);
            grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            for(int i=0;i<5;i++)
            {
                rig.position+=new Vector3(.01f,0,.04f);
                rig.Rotate(0,3,0);
                grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender);
                var grip=grab.GetAttachTransform(hand);
                var target=hand.GetAttachTransform(grab);
                Assert.Less(Vector3.Distance(grip.position,target.position),.001f,side);
                Assert.Less(Quaternion.Angle(grip.rotation,target.rotation),.1f,side);
            }
            manager.SelectExit((IXRSelectInteractor)hand,grab);
            Assert.IsFalse(grab.isSelected);
            Assert.IsTrue(!body.isKinematic && body.useGravity);
            yield return null;
        }
        yield return SceneManager.LoadSceneAsync("Menu");
    }

    [UnityTest,Timeout(120000)]
    public IEnumerator DarkSkyAndGround()
    {
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        var original=RenderSettings.skybox;
        var ambient=RenderSettings.ambientMode;
        float reflections=RenderSettings.reflectionIntensity;
        Call(Find("Phone.OperatorConsole"),"OpenDesk",true);
        var desk=Find("Maps.MapDesk");
        var doc=Get(desk,"draft");
        Call(doc,"Allocate",10f,0);
        var weather=Game("Maps.Weather").GetProperty("Night",Flags).GetValue(null);
        var sky=Activator.CreateInstance(Game("Maps.Picture"));
        Set(sky,"width",16);Set(sky,"height",8);
        Set(sky,"rgb",Enumerable.Repeat((byte)255,384).ToArray());
        Set(weather,"panorama",sky);
        Set(doc,"weather",weather);
        Call(desk,"Edit",doc,true);
        var world=Get(desk,"world");
        var view=(Camera)Get(desk,"view");
        var capture=Game("Maps.Pictures").GetMethod("Capture",Flags);
        double Brightness(float pitch,bool chart=false)
        {
            view.transform.SetPositionAndRotation(new Vector3(250,14,250),Quaternion.Euler(pitch,0,0));
            var picture=capture.Invoke(null,new[]{view,world,chart});
            var rgb=(byte[])Get(picture,"rgb");
            return rgb.Where((_,i)=>i%101==0).Average(b=>(double)b);
        }
        yield return null;
        Assert.Less(Brightness(90),20,"night terrain");
        Assert.Less(Brightness(-80),25,"night sky");
        Set(weather,"intensity",0f);
        for(int i=-1;i<=3;i++)
        {
            Set(weather,"sky",i);
            Set(doc,"weather",weather);
            Call(world,"UpdateLight");
            yield return null;
            Assert.Less(Brightness(-80),1,"sky "+i);
            Assert.Less(Brightness(90),1,"terrain "+i);
        }
        Assert.Greater(Brightness(90,true),30,"readable operator chart");
        Assert.Less(Brightness(90),1,"chart restored dark lighting");
        var lamp=new GameObject("Local light").AddComponent<Light>();
        lamp.transform.position=new Vector3(250,12,250);
        lamp.type=LightType.Point;
        lamp.intensity=10;
        lamp.range=10;
        yield return null;
        Assert.Greater(Brightness(90),10,"local light still works");
        UnityEngine.Object.Destroy(lamp.gameObject);
        var lake=Call(desk,"SceneryAt",Enum.Parse(Game("Maps.Kind"),"Model"),new Vector3(250,10,250));
        Set(lake,"offset",1f);
        Call(desk,"Add",lake);
        yield return null;
        Assert.Less(Brightness(90),1,"dark water");
        var target=view.targetTexture;
        var previous=RenderTexture.active;
        var pixel=new Texture2D(1,1,TextureFormat.RGBA32,false);
        try
        {
            view.cullingMask&=~(1<<29);
            view.Render();
            RenderTexture.active=target;
            pixel.ReadPixels(new Rect(target.width/2,target.height/2,1,1),0,0);
            Assert.Greater(pixel.GetPixel(0,0).a,.99f,"editor background leaking through the water");
        }
        finally
        {
            RenderTexture.active=previous;
            UnityEngine.Object.Destroy(pixel);
        }
        Call(desk,"Leave");
        yield return null;
        Assert.AreSame(original,RenderSettings.skybox);
        Assert.AreEqual(ambient,RenderSettings.ambientMode);
        Assert.AreEqual(reflections,RenderSettings.reflectionIntensity);
    }

    [UnityTest,Timeout(120000)]
    public IEnumerator SceneryAndWater()
    {
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        Call(Find("Phone.OperatorConsole"),"OpenDesk",true);
        var desk=Find("Maps.MapDesk");
        var doc=Get(desk,"draft");
        Call(doc,"Allocate",10f,0);
        var sky=Activator.CreateInstance(Game("Maps.Picture"));
        Set(sky,"width",16);Set(sky,"height",8);
        Set(sky,"rgb",Enumerable.Repeat((byte)170,384).ToArray());
        var weather=Get(doc,"weather");
        Set(weather,"sky",-1);Set(weather,"panorama",sky);
        Set(weather,"pitch",32f);Set(weather,"yaw",117f);Set(weather,"color",Color.yellow);Set(weather,"intensity",2.4f);
        Set(doc,"weather",weather);
        var shape=Activator.CreateInstance(Game("Maps.Geometry"));
        Set(shape,"name","Тестовый навес");
        Set(shape,"points",new[]{Vector3.zero,Vector3.right,Vector3.up,Vector3.forward});
        Set(shape,"indices",new[]{0,2,1,0,1,3,0,3,2,1,2,3});
        ((IList)Get(doc,"models")).Add(shape);
        var recording=Activator.CreateInstance(Game("Maps.Recording"));
        Set(recording,"name","Звук");Set(recording,"rate",8000);Set(recording,"mono",new byte[16000]);
        ((IList)Get(doc,"audio")).Add(recording);
        Call(desk,"Edit",doc,true);
        object Add(string kind,int asset,float x)
        {
            var m=Call(desk,"SceneryAt",Enum.Parse(Game("Maps.Kind"),kind),new Vector3(x,10,75));
            Set(m,"asset",asset);
            if(kind=="Start" || kind=="Exit")Set(m,"offset",0f);
            Call(desk,"Add",m);return m;
        }
        Add("Start",0,90);Add("Exit",0,160);
        Add("Model",0,110);
        for(int i=1;i<=5;i++)Add("Model",i,180+i*20);
        var pole=Add("Model",6,300);
        var list=(IList)Get(doc,"objects");
        var node=GameObject.Find("PowerPole(Clone)");
        var solids=node.GetComponentsInChildren<Collider>(true);
        Assert.AreEqual(2,solids.Length);
        Physics.SyncTransforms();
        Ray Across(float x,float y)=>new Ray(node.transform.TransformPoint(x,y,-1),node.transform.forward);
        Assert.IsTrue(solids.OfType<CapsuleCollider>().Single().Raycast(Across(0,1.6f),out _,2));
        Assert.IsTrue(solids.OfType<BoxCollider>().Single().Raycast(Across(1,8.08f),out _,2));
        Assert.IsFalse(solids.Any(c=>c.Raycast(Across(1,1.6f),out _,2)));
        var previous=list[list.Count-1];
        Set(pole,"intangible",true);
        list[list.Count-1]=pole;
        Call(desk,"Commit",previous);
        Assert.IsTrue(solids.All(c=>!c.enabled));
        Call(desk,"Undo",false);
        Assert.IsTrue(solids.All(c=>c.enabled));
        Add("Speaker",-1,125);
        var obj=Add("Model",-1,130);
        yield return null;
        Assert.AreEqual(16,RenderSettings.skybox.GetTexture("_MainTex").width);
        var mesh=GameObject.Find("Тестовый навес").GetComponent<MeshCollider>();
        Assert.IsTrue(mesh.enabled && mesh.sharedMesh.vertexCount==4);
        var old=list[list.Count-1];Set(obj,"intangible",true);Set(obj,"scale",3f);
        list[list.Count-1]=obj;
        Call(desk,"Commit",old);
        Assert.IsFalse(mesh.enabled);
        Assert.AreEqual(3,mesh.transform.localScale.x);
        Call(desk,"Undo",false);
        Assert.IsTrue(mesh.enabled);
        var water=GameObject.Find("Вода");
        Assert.AreEqual(.5f,water.transform.position.y-water.GetComponent<BoxCollider>().bounds.max.y,.001f);
        Assert.AreEqual("Forest/Lake",water.GetComponent<Renderer>().sharedMaterial.shader.name);
        var chart=Game("Maps.Pictures").GetMethod("Capture",Flags).Invoke(null,new[]{Get(desk,"view"),Get(desk,"world"),true});
        Call(desk,"SetChart",chart);
        Call(desk,"Add",list[1]);
        Assert.IsTrue((bool)Get(doc,"stale"));
        Call(desk,"Undo",false);
        Assert.IsFalse((bool)Get(doc,"stale"));
        Call(desk,"Launch",doc);
        for(int i=0;i<600 && SceneManager.GetActiveScene().name!="CustomMap";i++) yield return null;
        yield return null;yield return null;
        Assert.AreEqual("CustomMap",SceneManager.GetActiveScene().name);
        var sun=SceneManager.GetActiveScene().GetRootGameObjects().Select(r=>r.GetComponent<Light>()).First(l=>l);
        Assert.AreEqual(2.4f,sun.intensity);
        Assert.AreEqual(Color.yellow,sun.color);
        CheckCheats();
        Assert.Less(Quaternion.Angle(Quaternion.Euler(32,117,0),sun.transform.rotation),.1f);
        var audio=GameObject.Find("Звук").GetComponent<AudioSource>();
        Assert.IsTrue(audio.loop && audio.clip.samples==8000 && audio.spatialBlend==1 && audio.volume==.65f && audio.maxDistance==35);
        Assert.IsTrue(GameObject.Find("Тестовый навес").GetComponent<MeshCollider>().enabled);
        Assert.IsTrue(GameObject.Find("PowerPole(Clone)").GetComponent<CapsuleCollider>().enabled);
        Assert.AreEqual(1,UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Length);
        yield return SceneManager.LoadSceneAsync("Menu");yield return null;
        Call(Find("Maps.MapDesk"),"Leave");yield return null;
        yield return SceneManager.LoadSceneAsync("SampleScene");yield return null;
        var lake=(Component)Find("Maps.LakeReflection");
        Assert.AreEqual(3.432757f,lake.transform.position.y,.001f);
        Assert.AreEqual(.5f,lake.transform.position.y-lake.GetComponent<BoxCollider>().bounds.max.y,.001f);
        yield return SceneManager.LoadSceneAsync("Menu");
    }

    [UnityTest,Timeout(120000)]
    public IEnumerator GenerateAndEditRecipe()
    {
        yield return SceneManager.LoadSceneAsync("Menu");
        yield return null;
        Call(Find("Phone.OperatorConsole"),"OpenDesk",true);
        var desk=Find("Maps.MapDesk");
        var draft=Get(desk,"draft");
        Call(desk,"OpenRecipe");
        Call(desk,"ReadRecipe","{\"version\":1,\"size\":[240,200],\"player\":{\"position\":[242,10]}}");
        Assert.IsNull(Get(desk,"recipe"));
        StringAssert.Contains("player.position",(string)Get(desk,"recipeError"));
        Call(desk,"BackFromRecipe");
        Assert.AreSame(draft,Get(desk,"draft"));
        Call(desk,"OpenRecipe");
        string reply="Вот карта\n```json\n{\"version\":1,\"size\":[240,200],\"terrain\":{\"type\":\"flat\"},\"roads\":[{\"points\":[[0,60],[240,60]],\"powerPoles\":{\"spacing\":40}}]}\n```\nГотово";
        Call(desk,"ReadRecipe",reply);
        Assert.IsNull(Get(desk,"recipeError"));
        Call(desk,"GenerateRecipe");
        while(Get(desk,"page").ToString()=="Busy")yield return null;
        Assert.AreEqual("Edit",Get(desk,"page").ToString(),(string)Get(desk,"recipeError"));
        var doc=Get(desk,"map");
        Assert.IsTrue((bool)Get(desk,"dirty") && (bool)Get(doc,"automaticChart"));
        Assert.IsEmpty((IList)Call(doc,"Issues"));
        Assert.IsNotNull(GameObject.Find("PowerPole(Clone)"));
        var heights=(float[,])Get(doc,"heights");
        float before=heights[256,256];
        var point=new Vector3(120,18,100);
        var brush=Get(desk,"brush");
        Set(brush,"tool",Enum.Parse(Game("Maps.Tool"),"Raise"));
        Call(brush,"Begin",point);
        Call(brush,"Apply",point,.25f,false);
        Assert.IsTrue((bool)Call(brush,"End",Get(desk,"history")));
        Assert.Greater(heights[256,256],before);
        Call(desk,"Undo",false);
        Assert.AreEqual(before,heights[256,256]);
        Call(desk,"Leave");
        yield return null;
    }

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
        Click(actions.Count-5); // Time field, next to the PC clock button.
        foreach(char c in "24:00")Call(desk,"Typed",c);
        Click(actions.Count-1);
        Assert.AreEqual("Props",Get(desk,"page").ToString(),"reject invalid time");
        foreach(char c in "23:59")Call(desk,"Typed",c);
        Assert.AreEqual(720,Get(doc,"phoneMinute"),"time is still a preview");
        Assert.AreEqual(100,Get(doc,"phoneCharge"),"only a preview");
        Click(actions.Count-1);
        Assert.AreEqual(1439,Get(doc,"phoneMinute"));
        Assert.AreEqual(37,Get(doc,"phoneCharge"));
        Call(desk,"Undo",false);
        Assert.AreEqual(720,Get(doc,"phoneMinute"));
        Assert.AreEqual(100,Get(doc,"phoneCharge"));
        Call(desk,"Undo",true);
        Assert.AreEqual(1439,Get(doc,"phoneMinute"));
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
        var phone=Find("Phone.PhoneController");
        string DisplayTime()=>Get(phone,"clock").GetType().GetProperty("text").GetValue(Get(phone,"clock")).ToString();
        Assert.AreEqual("23:59",DisplayTime());
        double start=(double)Get(phone,"clockStarted");
        // Use an exact origin here: (start + 60) - start can round below 60.
        Set(phone,"clockStarted",0d);
        Call(phone,"UpdateClock",59.99d);
        Assert.AreEqual("23:59",DisplayTime());
        Call(phone,"UpdateClock",60d);
        Assert.AreEqual("00:00",DisplayTime());
        Set(phone,"clockStarted",start-86400-120);
        Call(phone,"ReturnPhone");
        yield return null;
        Assert.AreEqual("00:01",DisplayTime(),"real elapsed time and return phone");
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
        phone=Find("Phone.PhoneController");
        Assert.AreEqual("23:59",DisplayTime(),"restart resets clock");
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
            Assert.AreEqual(-1,Get(Find("Phone.PhoneController"),"initialMinute"),name);
            Assert.AreEqual(100d,Charge(),name);
            Assert.IsNull(Find("Maps.Training"),name);
            Assert.AreEqual(3000,((Texture)Get(Find("Phone.OperatorConsole"),"map")).width,name);
            CheckCheats();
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
            var console=Find("Phone.OperatorConsole");
            phone=Find("Phone.PhoneController");
            Set(phone,"docked",false);
            Assert.IsFalse(keyboard.f8Key.wasPressedThisFrame);
            using(StateEvent.From(keyboard,out var f8))
            {
                keyboard.f8Key.WriteValueIntoEvent(1f,f8);
                InputSystem.QueueEvent(f8);
            }
            InputSystem.Update();
            Call(console,"Update");
            Assert.IsTrue(((Component)Get(console,"cheats")).gameObject.activeSelf,"F8 opens panel");
            Assert.IsFalse((bool)Get(phone,"docked"),"F8 does not return the handset");
            Call(phone,"ReturnPhone");
            Call(console,"TogglePanel");
            Call(console,"SwitchView",Enum.Parse(Get(console,"mode").GetType(),"Flight"));
            var camera=(Camera)Get(console,"observer");
            var position=camera.transform.position;
            using(StateEvent.From(keyboard,out var fly))
            {
                keyboard.f8Key.WriteValueIntoEvent(0f,fly);
                keyboard.wKey.WriteValueIntoEvent(1f,fly);
                InputSystem.QueueEvent(fly);
            }
            InputSystem.Update();
            Call(console,"Update");
            Assert.Greater(Vector3.Distance(camera.transform.position,position),0,"fly forwards");
            Assert.AreEqual(position,Camera.main.transform.position);
            Call(console,"ResetCheats");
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
