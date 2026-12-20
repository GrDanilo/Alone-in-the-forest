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
            d.phoneMinute=1439;
            MapFile.Save(path,d);
            Check(MapFile.Load(path).phoneCharge==37,"initial charge");
            Check(MapFile.Load(path).phoneMinute==1439,"initial clock 23:59");
            foreach(int invalid in new[]{-2,1440})
            {
                d.phoneMinute=invalid;
                try { MapFile.Save(path,d); throw new Exception("invalid start time"); }
                catch(InvalidDataException) { Check(MapFile.Load(path).phoneMinute==1439,"reject start time "+invalid); }
            }
            d.phoneMinute=1439;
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
            // The empty V3 extension has a flag, seven 32-bit values and three zero lengths.
            int v3=data.Length-32-sizeof(short);
            int v2=v3-41;
            Fixture(3,v3);
            Check(MapFile.Load(path).phoneMinute==-1,"legacy v3 follows PC clock");
            data[v3]=0xa0; data[v3+1]=5;
            Fixture(4,v3+2);
            Rejected("reject 24:00 in file");
            Fixture(1,v2-1);
            var legacy=MapFile.Load(path);
            Check(legacy.phoneCharge==100 && legacy.phoneMinute==-1 && legacy.id==d.id && legacy.chart.width==128,"v1 defaults to 100");
            Fixture(2,v2);
            var old=MapFile.Load(path);
            Check(old.phoneCharge==37 && old.weather.intensity==1.35f && old.phoneMinute==-1,"legacy v2");
            data[v2-1]=101;
            Fixture(2,v2);
            Rejected("reject 101 percent");
            data[v2-1]=0;
            Fixture(2,v2);
            Check(MapFile.Load(path).phoneCharge==0,"empty battery");
            using(var f=File.OpenWrite(path)) { f.Position=f.Length-33; f.WriteByte(42); }
            Rejected("checksum");
            using(var f=File.OpenWrite(path)) { f.Position=24; f.WriteByte(255); }
            Rejected("name bound");
            File.WriteAllBytes(path,new byte[20]);
            Rejected("truncation");
            CheckScenery(path,copy);
            CheckRecipe(path);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            File.Delete(path);
        }
    }

    static void CheckRecipe(string path)
    {
        var guide=File.ReadAllText(MapRecipe.GuidePath);
        string sample=guide[guide.IndexOf('{')..];
        var recipe=MapRecipe.Parse("Карта\n~~~\n"+sample+"\n~~~\nГотово.");
        var d=recipe.Generate();
        var same=recipe.Generate();
        Check(d.id!=same.id && d.trees.Count>0 && d.trees.SequenceEqual(same.trees) &&
            d.objects.SequenceEqual(same.objects) && d.heights.Cast<float>().SequenceEqual(same.heights.Cast<float>()),"JSON deterministic generation");
        Check(d.objects.Count(m=>m.Water)==1 && d.objects.Any(m=>m.kind==Kind.Model && m.asset==6) &&
            d.objects.Count(m=>m.kind==Kind.Model && m.asset==1)==5 && d.objects.Count(m=>m.kind==Kind.Speaker)==2 &&
            d.objects.Any(d.Safe) && d.objects.Any(m=>m.kind==Kind.Signal && m.bars==0),"JSON guide example");
        MapFile.Save(path,d);
        var copy=MapFile.Load(path);
        Check(copy.phoneMinute==1120 && copy.phoneCharge==31 && copy.trees.SequenceEqual(d.trees) &&
            copy.objects.Count==d.objects.Count && copy.objects.Any(copy.Safe),"JSON to AITF");
        var small=MapRecipe.Parse("{\"version\":1,\"size\":[100,160],\"forest\":{\"density\":0},\"environment\":{\"sky\":\"night\"}}").Generate();
        Check(small.trees.Count==0 && small.weather.sky==1 && small.objects.Any(small.Safe),"JSON defaults");
        foreach(var bad in new[]{"{}", "[]", "{\"version\":2,\"size\":[100,100]}", "{\"version\":1,\"size\":[100,1500]}",
            "{\"version\":1,\"size\":[100,100],\"size\":[200,100]}", "{\"version\":1,\"size\":[100,100],\"lakes\":[{\"center\":[10,20],\"radius\":[30,30]}]}",
            "{\"version\":1,\"size\":[200,200],\"player\":{\"time\":\"24:00\"}}",
            "{\"version\":1,\"size\":[200,200],\"objects\":[{\"type\":\"unknown\",\"position\":[5,5]}]}",
            "{\"version\":1,\"size\":[200,200],\"roads\":[{\"points\":[[0,0],[201,10]]}]}",
            "{\"version\":1,\"size\":[200,200],\"forest\":{\"density\":NaN}}",new string('x',MapRecipe.Limit+1)})
        {
            try { MapRecipe.Parse(bad);throw new Exception("Invalid JSON accepted"); }
            catch(InvalidDataException) {}
        }
        Check(true,"JSON rejects invalid descriptions");
    }

    static void CheckScenery(string path,MapData d)
    {
        var assets=SceneryCatalog.Load();
        Check(assets && assets.props.Length==Media.Props.Length-1 && assets.props.All(p=>p && p.GetComponentInChildren<MeshRenderer>()) &&
            assets.sounds.All(a=>a) && assets.skies.All(s=>s) && assets.click && assets.confirm && assets.hover &&
            assets.water && !ShaderUtil.ShaderHasError(assets.water.shader),"scenery and water shader");
        File.WriteAllText(path,"v 0 0 0\nv 2 0 0\nv 2 0 2\nv 0 0 2\nf -4/1 -3/2 -2/3 -1/4\n");
        var g=Media.Obj(path);
        Check(g.indices.Length==6 && g.points.Length==4,"quad with negative OBJ indices");
        d.models.Add(g);
        File.WriteAllText(path,"v NaN 0 1\nf 1 2 3");
        try { Media.Obj(path); throw new Exception("invalid OBJ"); }
        catch(InvalidDataException){Check(true,"invalid OBJ rejected");}
        using(var w=new BinaryWriter(File.Create(path)))
        {
            w.Write(0x46464952);w.Write(36+16000);w.Write(0x45564157);w.Write(0x20746d66);w.Write(16);
            w.Write((short)1);w.Write((short)1);w.Write(8000);w.Write(16000);w.Write((short)2);w.Write((short)16);
            w.Write(0x61746164);w.Write(16000);
            for(int i=0;i<8000;i++)w.Write((short)(5000*Math.Sin(i*.2)));
        }
        d.audio.Add(Media.Wave(path));
        Check(d.audio[0].mono.Length==16000,"WAV decoded");
        d.weather=new Weather{sky=-1,panorama=new Picture{width=8,height=4,rgb=new byte[96]},pitch=22,yaw=115,intensity=2.1f,color=Color.cyan};
        d.objects.Add(new Marker{kind=Kind.Model,asset=6,x=14,z=9,size=Vector3.one,scale=1.5f,yaw=90});
        d.objects.Add(new Marker{kind=Kind.Speaker,asset=-1,x=5,z=8,size=Vector3.one,volume=.42f,range=77});
        d.objects.Add(new Marker{kind=Kind.Model,asset=-1,x=8,z=12,size=Vector3.one,scale=2,intangible=true,pitch=17,roll=5});
        d.automaticChart=true;
        d.phoneMinute=0;
        MapFile.Save(path,d);
        var copy=MapFile.Load(path);
        Check(copy.phoneMinute==0,"midnight with embedded media");
        var pole=copy.objects[^3];
        Check(pole.asset==6 && pole.scale==1.5f && pole.yaw==90 && assets.props[pole.asset-1].name=="PowerPole","power pole roundtrip");
        Check(copy.automaticChart && copy.weather.sky==-1 && copy.weather.color==Color.cyan && copy.weather.panorama.rgb.Length==96 &&
              copy.models[0].indices.SequenceEqual(g.indices) && copy.audio[0].mono.SequenceEqual(d.audio[0].mono) &&
              copy.objects[^1].intangible && copy.objects[^1].pitch==17 && copy.objects[^2].range==77,"scenery roundtrip");
        var chart=new Picture{width=200,height=100,rgb=new byte[60000]};
        Pictures.Exits(chart,d);
        Check(chart.rgb[3*(8*200+40)]==255 && chart.rgb[0]==0 && chart.rgb[3*(8*200+8)]==0,"evacuation overlay");
        copy.models[0].indices[1]=int.MaxValue;
        try { MapFile.Save(path,copy);throw new Exception("unsafe index"); }
        catch(InvalidDataException){Check(MapFile.Load(path).models.Count==1,"bad mesh preserves map");}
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
