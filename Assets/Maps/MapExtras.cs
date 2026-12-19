using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Forest.Maps
{
    public static partial class MapFile
    {
        static void CheckExtras(MapData d)
        {
            var e=d.weather;
            Require(e.sky>=-1 && e.sky<Media.Skies.Length && (e.sky!=-1 || e.panorama!=null) &&
                Range(e.pitch,-90,90) && Range(e.yaw,0,360) && Range(e.intensity,0,5) &&
                Range(e.color.r,0,1) && Range(e.color.g,0,1) && Range(e.color.b,0,1),"небо и свет");
            if(e.panorama!=null)
            {
                var p=e.panorama;
                ImageSize(p.width,p.height,4096);
                Require(p.width==2*p.height && p.rgb.Length==p.width*p.height*3,"панорама 2:1");
            }
            Require(d.audio.Count<=Media.MaxItems && d.models.Count<=Media.MaxItems,"каталог ресурсов");
            int bytes=0;
            foreach(var a in d.audio)
            {
                CheckName(a.name);
                Require(a.rate>=8000 && a.rate<=96000 && a.mono.Length>=2 && a.mono.Length<=Media.MaxAudio &&
                    a.mono.Length%2==0 && a.mono.Length<=360*a.rate,"звук");
                bytes+=a.mono.Length;
            }
            foreach(var g in d.models)
            {
                CheckName(g.name);
                Require(g.points.Length>=3 && g.points.Length<=Media.Vertices && g.indices.Length>=3 &&
                    g.indices.Length<=Media.Indices && g.indices.Length%3==0,"размер модели");
                foreach(var p in g.points)
                    Require(Range(p.x,-101,101) && Range(p.y,-101,101) && Range(p.z,-101,101),"вершина");
                foreach(int i in g.indices)Require(i>=0 && i<g.points.Length,"индекс вершины");
                for(int i=0;i<g.indices.Length;i+=3)
                {
                    Vector3 a=g.points[g.indices[i]],b=g.points[g.indices[i+1]],c=g.points[g.indices[i+2]];
                    Require(Vector3.Cross(b-a,c-a).sqrMagnitude>1e-20f,"пустой треугольник");
                }
                bytes+=g.points.Length*12+g.indices.Length*4;
            }
            Require(bytes<=Media.MaxBytes,"вложения OBJ и WAV занимают больше 32 МиБ");
            int sources=0,triangles=0,props=0;
            foreach(var o in d.objects)
            {
                if(o.kind==Kind.Speaker)
                {
                    Require(o.asset>=-d.audio.Count && o.asset<Media.Sounds.Length &&
                        Range(o.volume,0,1) && Range(o.range,1,500),"источник звука");
                    sources++;
                }
                if(o.kind!=Kind.Model)continue;
                Require(o.asset>=-d.models.Count && o.asset<Media.Props.Length &&
                    Range(o.scale,.05f,20) && Range(o.pitch,-180,180) && Range(o.roll,-180,180),"модель");
                if(o.asset<0)triangles+=d.models[-1-o.asset].indices.Length/3;
                props+=o.asset==2?8:1;
            }
            Require(sources<=64 && triangles<=1500000 && props<=256,"слишком много моделей или источников звука");
        }

        static void CheckName(string s)=>Require(!string.IsNullOrWhiteSpace(s) && s.Length<=64 && !s.Any(char.IsControl),"имя ресурса");
        static void NameOut(BinaryWriter w,string s)
        {
            var bytes=Utf8.GetBytes(s);
            w.Write(bytes.Length);w.Write(bytes);
        }
        static string NameIn(BinaryReader r)
        {
            int n=r.ReadInt32();
            Require(n>0 && n<=256,"длина имени ресурса");
            return Utf8.GetString(Bytes(r,n));
        }
        static void ExtrasOut(BinaryWriter w,MapData d)
        {
            var e=d.weather;
            w.Write(d.automaticChart);
            w.Write(e.sky);w.Write(e.pitch);w.Write(e.yaw);w.Write(e.intensity);
            w.Write(e.color.r);w.Write(e.color.g);w.Write(e.color.b);
            PictureOut(w,e.panorama);
            w.Write(d.audio.Count);
            foreach(var a in d.audio)
            {
                NameOut(w,a.name);w.Write(a.rate);w.Write(a.mono.Length);w.Write(a.mono);
            }
            w.Write(d.models.Count);
            foreach(var g in d.models)
            {
                NameOut(w,g.name);w.Write(g.points.Length);w.Write(g.indices.Length);
                foreach(var p in g.points){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
                foreach(int i in g.indices)w.Write(i);
            }
            foreach(var o in d.objects)
            {
                if(o.kind==Kind.Speaker){w.Write(o.asset);w.Write(o.volume);w.Write(o.range);}
                if(o.kind!=Kind.Model)continue;
                w.Write(o.asset);w.Write(o.pitch);w.Write(o.roll);w.Write(o.scale);w.Write(o.intangible);
            }
        }
        static void ExtrasIn(BinaryReader r,MapData d)
        {
            d.automaticChart=r.ReadBoolean();
            d.weather=new Weather{sky=r.ReadInt32(),pitch=r.ReadSingle(),yaw=r.ReadSingle(),intensity=r.ReadSingle(),
                color=new Color(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),panorama=PictureIn(r,4096)};
            int count=r.ReadInt32(),left=Media.MaxBytes;
            Require(count>=0 && count<=Media.MaxItems,"число звуков");
            for(int i=0;i<count;i++)
            {
                string name=NameIn(r);
                int rate=r.ReadInt32(),n=r.ReadInt32();
                Require(n>=2 && n<=Media.MaxAudio && n<=left,"размер звука");
                left-=n;
                d.audio.Add(new Recording{name=name,rate=rate,mono=Bytes(r,n)});
            }
            count=r.ReadInt32();
            Require(count>=0 && count<=Media.MaxItems,"число моделей");
            for(int i=0;i<count;i++)
            {
                string name=NameIn(r);
                int n=r.ReadInt32(),m=r.ReadInt32();
                Require(n>=3 && n<=Media.Vertices && m>=3 && m<=Media.Indices && n*12+m*4<=left,"размер сетки");
                left-=n*12+m*4;
                var g=new Geometry{name=name,points=new Vector3[n],indices=new int[m]};
                for(int k=0;k<n;k++)g.points[k]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                for(int k=0;k<m;k++)g.indices[k]=r.ReadInt32();
                d.models.Add(g);
            }
            for(int i=0;i<d.objects.Count;i++)
            {
                var o=d.objects[i];
                if(o.kind==Kind.Speaker){o.asset=r.ReadInt32();o.volume=r.ReadSingle();o.range=r.ReadSingle();}
                if(o.kind==Kind.Model){o.asset=r.ReadInt32();o.pitch=r.ReadSingle();o.roll=r.ReadSingle();o.scale=r.ReadSingle();o.intangible=r.ReadBoolean();}
                d.objects[i]=o;
            }
        }
    }
}
