using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Forest.Maps
{
    // Recipe v1 is an input language. Only ordinary editable MapData reaches the AITF writer.
    public sealed class MapRecipe
    {
        public const int Limit=65536;
        public const string Guide="AITF_AI_Guide.txt";
        public static string GuidePath=>Path.GetFullPath(Path.Combine(Application.dataPath,"..","docs",Guide));
        public string json,name;
        public int width,length,seed,charge,minute;
        public Weather weather;
        public float height,roughness,density,grass;
        public readonly List<(Vector2 center,Vector2 radius,float depth,float irregularity)> lakes=new();
        public readonly List<(Vector2 center,float radius,float depth)> marshes=new();
        public readonly List<(Vector2 center,float radius,float density)> patches=new();
        public readonly List<(Vector2 center,float radius,int houses)> villages=new();
        public readonly List<(Vector2[] points,float width,int soil,float spacing,float offset)> roads=new();
        public readonly List<Marker> markers=new();

        public MapData Generate()=>new RecipeGenerator(this).Generate();
        public static MapRecipe Parse(string reply)
        {
            if(string.IsNullOrWhiteSpace(reply))throw new InvalidDataException("Скопируйте ответ DeepSeek с описанием карты.");
            if(reply.Length>Limit)throw new InvalidDataException("Ответ длиннее 65 536 знаков. Скопируйте только JSON.");
            int fence=reply.IndexOf("```json",StringComparison.OrdinalIgnoreCase);
            if(fence>=0)
            {
                reply=reply[(fence+7)..];
                int end=reply.IndexOf("```",StringComparison.Ordinal);
                if(end>=0)reply=reply[..end];
            }
            int first=reply.IndexOf('{'),last=reply.LastIndexOf('}');
            if(first<0 || last<first || reply[..first].TrimEnd().EndsWith("["))
                throw new InvalidDataException("Нужен один объект JSON в фигурных скобках. Проверьте, что ответ скопирован полностью.");
            string source=reply[first..(last+1)];
            using var reader=new JsonTextReader(new StringReader(source)){MaxDepth=16,DateParseHandling=DateParseHandling.None};
            try
            {
                var root=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if(reader.Read())throw new InvalidDataException("Вставьте описание только одной карты.");
                var result=new MapRecipe{json=source};
                result.Read(root);
                return result;
            }
            catch(JsonReaderException e)
            {
                throw new InvalidDataException($"JSON, строка {e.LineNumber}, позиция {e.LinePosition}. Проверьте скобки, запятые, кавычки и повторяющиеся поля.");
            }
        }

        static InvalidDataException Error(JToken t,string why)=>new((t.Path==""?"Карта":t.Path)+" — "+why);
        static JObject Fields(JToken value,params string[] keys)
        {
            if(value is not JObject o)throw Error(value,"ожидается объект в фигурных скобках.");
            foreach(var p in o.Properties())
                if(!keys.Contains(p.Name))throw Error(p,"неизвестное поле. Проверьте инструкцию версии 1.");
            return o;
        }
        static JObject Section(JObject o,string key,params string[] fields)=>o[key]==null?new JObject():Fields(o[key],fields);
        static JArray ArrayOf(JToken token,int min,int max)
        {
            if(token is not JArray a || a.Count<min || a.Count>max)
                throw Error(token,min==max?$"нужен массив из {min} значений.":$"нужен массив от {min} до {max} элементов.");
            return a;
        }
        static JArray Items(JObject o,string key,int max)=>o[key]==null?new JArray():ArrayOf(o[key],0,max);
        static JToken Need(JObject o,string key)=>o[key]??throw Error(o,"добавьте поле "+key+".");
        static float Number(JToken t,float low,float high,bool integer=false)
        {
            if(t.Type==JTokenType.Integer || t.Type==JTokenType.Float)
            {
                double d=(double)t;
                if(d>=low && d<=high && (!integer || d==Math.Truncate(d)))return (float)d;
            }
            throw Error(t,$"нужно {(integer?"целое ":"")}число от {low} до {high}.");
        }
        static float Num(JObject o,string key,float def,float lo,float hi)=>o[key]==null?def:Number(o[key],lo,hi);
        static int Int(JObject o,string key,int def,int lo,int hi)=>o[key]==null?def:(int)Number(o[key],lo,hi,true);
        static string Str(JObject o,string key,string def)
        {
            var t=o[key];
            if(t==null)return def;
            if(t.Type!=JTokenType.String)throw Error(t,"ожидается строка.");
            return ((string)t).Trim();
        }
        static int Choice(JObject o,string key,string def,params string[] names)
        {
            string s=Str(o,key,def);
            int i=Array.FindIndex(names,v=>v.Equals(s,StringComparison.OrdinalIgnoreCase));
            if(i<0)throw Error(o[key]??o,"допустимы "+string.Join(", ",names)+".");
            return i;
        }
        static Vector2 Pair(JToken t,float lo,float hi)
        {
            var a=ArrayOf(t,2,2);
            return new Vector2(Number(a[0],lo,hi),Number(a[1],lo,hi));
        }
        Vector2 Point(JToken t,float edge=0)
        {
            var a=ArrayOf(t,2,2);
            return new Vector2(Number(a[0],edge,width-edge),Number(a[1],edge,length-edge));
        }
        static Marker At(Kind kind,Vector2 p)=>new(){kind=kind,x=p.x,z=p.y,size=Vector3.one,scale=1};

        void Read(JObject root)
        {
            Fields(root,"version","name","size","seed","terrain","forest","lakes","marshes","villages","roads",
                "player","evacuation","signals","objects","sounds","environment");
            Number(Need(root,"version"),1,1,true);
            name=Str(root,"name","Новый лес");
            if(name.Length<1 || name.Length>48 || name.Any(char.IsControl) || name.Any(char.IsSurrogate))
                throw Error(root,"name — от 1 до 48 знаков без переносов строк и эмодзи.");
            var size=ArrayOf(Need(root,"size"),2,2);
            width=(int)Number(size[0],100,800,true);
            length=(int)Number(size[1],100,800,true);
            seed=Int(root,"seed",42,0,9999999);
            var terrain=Section(root,"terrain","type","height","roughness");
            int type=Choice(terrain,"type","hills","flat","hills","mountains");
            height=Num(terrain,"height",type==0?0:type==1?25:75,0,140);
            if(type==0)height=0;
            roughness=Num(terrain,"roughness",type==2?.7f:.35f,0,1);
            var forest=Section(root,"forest","density","grass","patches");
            density=Num(forest,"density",.55f,0,1);
            grass=Num(forest,"grass",.45f,0,1);
            foreach(var value in Items(forest,"patches",32))
            {
                var o=Fields(value,"center","radius","density");
                patches.Add((Point(Need(o,"center")),Num(o,"radius",25,3,500),Num(o,"density",0,0,1)));
            }
            foreach(var value in Items(root,"lakes",8))
            {
                var o=Fields(value,"center","radius","depth","irregularity");
                var center=Point(Need(o,"center"));
                var radius=Pair(Need(o,"radius"),8,375);
                if(center.x<radius.x+2 || center.y<radius.y+2 || width-center.x<radius.x+2 || length-center.y<radius.y+2)
                    throw Error(o,"озеро должно помещаться на карте с запасом 2 м.");
                foreach(var other in lakes)
                    if(Math.Abs(center.x-other.center.x)<radius.x+other.radius.x+4 &&
                       Math.Abs(center.y-other.center.y)<radius.y+other.radius.y+4)
                        throw Error(o,"прямоугольники озёр должны быть разделены полосой суши от 4 м.");
                lakes.Add((center,radius,Num(o,"depth",3,1,15),Num(o,"irregularity",.25f,0,1)));
            }
            foreach(var value in Items(root,"marshes",12))
            {
                var o=Fields(value,"center","radius","depth");
                marshes.Add((Point(Need(o,"center")),Num(o,"radius",30,6,180),Num(o,"depth",2,0,10)));
            }
            foreach(var value in Items(root,"villages",8))
            {
                var o=Fields(value,"center","radius","houses");
                villages.Add((Point(Need(o,"center")),Num(o,"radius",42,16,180),Int(o,"houses",4,1,24)));
            }
            foreach(var value in Items(root,"roads",16))
            {
                var o=Fields(value,"points","width","surface","powerPoles");
                var points=ArrayOf(Need(o,"points"),2,32).Select(t=>Point(t)).ToArray();
                for(int i=1;i<points.Length;i++)if(Vector2.Distance(points[i-1],points[i])<1)
                    throw Error(o,"соседние точки дороги должны различаться хотя бы на метр.");
                float w=Num(o,"width",5,2,30);
                int surface=Choice(o,"surface","dirt","dirt","trail");
                var poles=Section(o,"powerPoles","spacing","offset");
                roads.Add((points,w,surface==0?2:3,o["powerPoles"]==null?0:Num(poles,"spacing",40,8,150),
                    Num(poles,"offset",w/2+2,-40,40)));
            }
            ReadScenario(root);
        }

        void ReadScenario(JObject root)
        {
            var env=Section(root,"environment","sky","sunIntensity","sunElevation","sunYaw","sunColor");
            int sky=Choice(env,"sky","day","day","night","panorama","blue");
            weather=sky==1?Weather.Night:Weather.Day;
            weather.sky=sky;
            weather.pitch=Num(env,"sunElevation",weather.pitch,-90,90);
            weather.yaw=Num(env,"sunYaw",weather.yaw,0,360);
            weather.intensity=Num(env,"sunIntensity",weather.intensity,0,5);
            if(env["sunColor"]!=null)
            {
                var rgb=ArrayOf(env["sunColor"],3,3);
                weather.color=new Color(Number(rgb[0],0,1),Number(rgb[1],0,1),Number(rgb[2],0,1));
            }
            var player=Section(root,"player","position","yaw","phoneCharge","time");
            charge=Int(player,"phoneCharge",100,0,100);
            string clock=Str(player,"time",sky==1?"00:00":"12:00");
            if(!DateTime.TryParseExact(clock,"HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,out var time))
                throw Error(player,"time — время в формате ЧЧ:ММ, от 00:00 до 23:59.");
            minute=time.Hour*60+time.Minute;
            var start=At(Kind.Start,player["position"]==null?new Vector2(width*.15f,length*.15f):Point(player["position"],3));
            start.yaw=Num(player,"yaw",0,0,360);
            markers.Add(start);
            var evac=Section(root,"evacuation","position","radius");
            var exit=At(Kind.Exit,evac["position"]==null?new Vector2(width*.85f,length*.85f):Point(evac["position"],2));
            float r=Num(evac,"radius",6,2,50);
            exit.size=new Vector3(r*2,12,r*2);
            exit.offset=-3;
            if(Math.Abs(exit.x-start.x)<r+2 && Math.Abs(exit.z-start.z)<r+2)
                throw Error(evac,"разнесите старт и зону эвакуации.");
            markers.Add(exit);
            foreach(var value in Items(root,"signals",64))
            {
                var o=Fields(value,"center","size","strength","priority","yaw");
                var m=At(Kind.Signal,Point(Need(o,"center")));
                var area=Pair(Need(o,"size"),1,1000);
                m.size=new Vector3(area.x,1,area.y);
                m.bars=Int(o,"strength",3,0,5);
                m.priority=Int(o,"priority",0,-100,100);
                m.yaw=Num(o,"yaw",0,0,360);
                markers.Add(m);
            }
            foreach(var value in Items(root,"objects",256))
            {
                var o=Fields(value,"type","position","yaw","pitch","roll","scale","offset","intangible");
                var m=At(Kind.Model,Point(Need(o,"position")));
                m.asset=1+Choice(o,"type","","house","pickup","shelter","rock","campfire","pole");
                m.yaw=Num(o,"yaw",0,0,360);
                m.pitch=Num(o,"pitch",0,-180,180);
                m.roll=Num(o,"roll",0,-180,180);
                m.scale=Num(o,"scale",1,.05f,20);
                m.offset=Num(o,"offset",0,-100,100);
                if(o["intangible"]!=null)
                {
                    if(o["intangible"].Type!=JTokenType.Boolean)throw Error(o,"intangible — true или false.");
                    m.intangible=(bool)o["intangible"];
                }
                markers.Add(m);
            }
            foreach(var value in Items(root,"sounds",64))
            {
                var o=Fields(value,"type","position","volume","range","offset");
                var m=At(Kind.Speaker,Point(Need(o,"position")));
                m.asset=Choice(o,"type","","crickets","horn");
                m.volume=Num(o,"volume",.65f,0,1);
                m.range=Num(o,"range",35,1,500);
                m.offset=Num(o,"offset",1.5f,-100,100);
                markers.Add(m);
            }
        }
    }
}
