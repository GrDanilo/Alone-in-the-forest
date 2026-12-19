using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Forest.Maps;
using Forest.Phone;

public static class MapChecks
{
    static void Check(bool ok,string field)
    {
        if(!ok) throw new Exception(field);
        Debug.Log("PASS AITF "+field);
    }

    [MenuItem("Tools/Forest/Проверить редактор карт")]
    public static void Run()
    {
        PhoneChecks.Run();
        var c=ForestCatalog.Load();
        Check(EditorBuildSettings.scenes[5].path=="Assets/Scenes/CustomMap.unity","scene");
        Check(c.rig.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>(true) &&
            c.rig.GetComponentsInChildren<Camera>(true).Count(cam=>cam.CompareTag("MainCamera"))==1,"XR origin");
        var d=new MapData{title="Ёлки",length=250};
        d.Allocate(10,2);
        Check(d.Issues().Count==3,"draft blocked");
        d.chart=new Picture{width=128,height=64,rgb=new byte[128*64*3]};
        d.walls[2]=d.icon=new Picture{width=2,height=2,rgb=new byte[12]};
        d.trees.Add(new Pine{x=5,z=5,type=1,scale=1});
        d.details[1][2,5]=12;
        d.objects.Add(new Marker{kind=Kind.Start,x=5,z=5,size=Vector3.one});
        d.objects.Add(new Marker{kind=Kind.Exit,x=100,z=20,size=Vector3.one*6});
        d.objects.Add(new Marker{kind=Kind.Signal,x=20,z=30,bars=2,priority=4,yaw=45,size=Vector3.one*10});
        Check(d.Issues().Count==1,"tree blocks spawn");
        d.objects.Add(new Marker{kind=Kind.Start,x=35,z=50,size=Vector3.one});
        string path=Path.Combine(Application.temporaryCachePath,Guid.NewGuid()+".aitf");
        var go=new GameObject("Map checks");
        try
        {
            MapFile.Save(path,d);
            d.title+=" 2";
            d.phoneCharge=37;
            MapFile.Save(path,d);
            Check(MapFile.Load(path).phoneCharge==37,"v2 initial charge");
            d.phoneCharge=-1;
            try { MapFile.Save(path,d); throw new Exception("negative charge"); }
            catch(InvalidDataException) { Check(MapFile.Load(path).phoneCharge==37,"reject negative charge"); }
            d.phoneCharge=37;
            Check(MapFile.Load(path,true).title==d.title,"replace and card");
            d.heights[0,0]=float.NaN;
            bool blocked=false;
            try { MapFile.Save(path,d); }
            catch(InvalidDataException) { blocked=true; }
            Check(blocked && MapFile.Load(path).heights[0,0]==.125f,"failed save preserves previous map");
            var copy=MapFile.Load(path);
            Check(copy.Issues().Count==0 && copy.id==d.id && copy.details[1][2,5]==12 &&
                copy.paint[8,12,2]==1 && copy.walls[2].width==2 && copy.trees.Count==1 &&
                copy.icon.height==2 && copy.objects[2].priority==4,"round trip");
            var world=go.AddComponent<MapWorld>();
            world.Build(copy,c);
            world.Zones();
            Check(world.surface && world.data.treeInstanceCount==1 && world.data.GetDetailLayer(5,2,1,1,1)[0,0]==12 &&
                Mathf.Abs(world.terrain.SampleHeight(new Vector3(30,0,20))-10)<.01f,"terrain");
            Check(go.GetComponentsInChildren<Death>().Length==4 && go.GetComponentInChildren<EndOfGame>() &&
                go.GetComponentInChildren<SignalZone>().strength==2,"triggers");
            void Rejected(string label)
            {
                try { MapFile.Load(path); }
                catch(IOException) { Check(true,label); return; }
                catch(InvalidDataException) { Check(true,label); return; }
                throw new Exception(label);
            }
            // Make a valid v1 fixture and a correctly checksummed invalid v2 file.
            byte[] data=File.ReadAllBytes(path);
            void Fixture(int version,int payload)
            {
                data[4]=(byte)version;
                using var sha=System.Security.Cryptography.SHA256.Create();
                var hash=sha.ComputeHash(data,0,payload);
                using var output=File.Create(path);
                output.Write(data,0,payload);
                output.Write(hash,0,hash.Length);
            }
            Fixture(1,data.Length-33);
            var legacy=MapFile.Load(path);
            Check(legacy.phoneCharge==100 && legacy.id==d.id && legacy.chart.width==128,"v1 defaults to 100");
            data[data.Length-33]=101;
            Fixture(2,data.Length-32);
            Rejected("reject 101 percent");
            data[data.Length-33]=0;
            Fixture(2,data.Length-32);
            Check(MapFile.Load(path).phoneCharge==0,"empty battery");
            using(var f=File.OpenWrite(path)) { f.Position=f.Length-33; f.WriteByte(42); }
            Rejected("checksum");
            using(var f=File.OpenWrite(path)) { f.Position=24; f.WriteByte(255); }
            Rejected("name bound");
            File.WriteAllBytes(path,new byte[20]);
            Rejected("truncation");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            File.Delete(path);
        }
    }

    public static void Build()
    {
        Run();
        var report=BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
            "Builds/Windows/Forest.exe",BuildTarget.StandaloneWindows64,BuildOptions.None);
        if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("Windows build failed");
    }
}
