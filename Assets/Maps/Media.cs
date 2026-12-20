using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forest.Maps
{
    public struct Weather
    {
        public int sky; // 0 original scene, 1..3 catalogue, -1 embedded 2:1 panorama
        public Picture panorama;
        public float pitch,yaw,intensity;
        public Color color;
        public static Weather Day=>new(){pitch=48,yaw=328,intensity=1.35f,color=Color.white};
        public static Weather Night=>new(){sky=1,pitch=40,yaw=150,intensity=.02f,color=new Color(.65f,.76f,1)};
    }

    public sealed class Recording
    {
        public string name;
        public int rate;
        public byte[] mono;
        public AudioClip Clip()
        {
            var data=new float[mono.Length/2];
            for(int i=0;i<data.Length;i++) data[i]=BitConverter.ToInt16(mono,2*i)/32768f;
            var clip=AudioClip.Create(name,data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }
    }

    public sealed class Geometry
    {
        public string name;
        public Vector3[] points;
        public int[] indices;
        public Mesh Mesh()
        {
            var mesh=new Mesh{name=name,indexFormat=points.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.vertices=points;
            mesh.triangles=indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // Only numeric geometry / mono PCM is passed to the game. mtllib, scripts,
    // paths and unrecognised records are never followed.
    public static class Media
    {
        public const int Vertices=80000,Indices=360000,MaxAudio=16*1024*1024;
        public const int MaxItems=24,MaxBytes=32*1024*1024;
        public static readonly string[] Props={"Вода","Домик","Пикап","Шалаш","Камень","Кострище","Столб ЛЭП"};
        public static readonly string[] Sounds={"Лес и сверчки","Гудок"};
        public static readonly string[] Skies={"Дневное небо","Ночной лес","Панорама","Голубой горизонт"};
        static void Test(bool ok,string field)
        {
            if(!ok)throw new InvalidDataException("Проверьте "+field);
        }
        static string Title(string path)
        {
            string s=Path.GetFileNameWithoutExtension(path);
            if(s.Length>60)s=s[..60];
            return string.IsNullOrWhiteSpace(s)?"Импорт":s;
        }
        public static Recording Wave(string path)
        {
            using var file=File.OpenRead(path);
            using var r=new BinaryReader(file);
            Test(file.Length>=44 && file.Length<=32*1024*1024 && r.ReadUInt32()==0x46464952,"WAV до 32 МиБ.");
            r.ReadUInt32();
            Test(r.ReadUInt32()==0x45564157,"сигнатуру WAVE.");
            int rate=0,channels=0,bits=0,format=0,count=0;
            long start=0;
            while(file.Position+8<=file.Length)
            {
                uint tag=r.ReadUInt32();
                int n=r.ReadInt32();
                long end=file.Position+n;
                Test(n>=0 && end<=file.Length,"длину блока WAV.");
                if(tag==0x20746d66 && n>=16)
                {
                    format=r.ReadUInt16(); channels=r.ReadUInt16(); rate=r.ReadInt32();
                    r.ReadUInt32(); r.ReadUInt16(); bits=r.ReadUInt16();
                }
                else if(tag==0x61746164){start=file.Position;count=n;}
                file.Position=end+(n&1);
            }
            Test(rate>=8000 && rate<=96000 && (channels==1 || channels==2) &&
                (format==1 && (bits==8 || bits==16 || bits==24 || bits==32) || format==3 && bits==32),
                "формат WAV. Нужен PCM 8/16/24/32 или Float32, моно/стерео, 8–96 кГц.");
            int block=channels*bits/8,frames=count/block;
            Test(frames>0 && count%block==0 && frames<=MaxAudio/2 && frames<=rate*180,"длительность WAV (до 180 с и 8 388 608 отсчётов).");
            file.Position=start;
            var pcm=new byte[frames*2];
            for(int i=0;i<frames;i++)
            {
                float sum=0;
                for(int c=0;c<channels;c++)
                {
                    float sample=format==3?r.ReadSingle():bits switch {
                        8=>(r.ReadByte()-128)/128f,16=>r.ReadInt16()/32768f,
                        24=>((r.ReadByte()<<8)|(r.ReadByte()<<16)|(r.ReadByte()<<24))/2147483648f,
                        _=>r.ReadInt32()/2147483648f};
                    Test(float.IsFinite(sample),"значения WAV.");
                    sum+=Math.Clamp(sample,-1,1);
                }
                short v=(short)(sum*32767/channels);
                pcm[2*i]=(byte)v; pcm[2*i+1]=(byte)(v>>8);
            }
            return new Recording{name=Title(path),rate=rate,mono=pcm};
        }
        public static Geometry Obj(string path)
        {
            using var f=File.OpenRead(path);
            Test(f.Length>0 && f.Length<=12*1024*1024,"размер OBJ (до 12 МиБ).");
            using var reader=new StreamReader(f,Encoding.UTF8,true);
            var vertices=new List<Vector3>();
            var faces=new List<int>();
            var bounds=new Bounds();
            float Number(string text)
            {
                Test(float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float v) && Math.Abs(v)<=100000,"числа в OBJ.");
                return v;
            }
            int Index(string s)
            {
                int sep=s.IndexOf('/');
                Test(int.TryParse(sep<0?s:s[..sep],NumberStyles.Integer,CultureInfo.InvariantCulture,out int id) && id!=0,"индекс OBJ.");
                id=id>0?id-1:vertices.Count+id;
                Test(id>=0 && id<vertices.Count,"ссылку на вершину OBJ.");
                return id;
            }
            string line;
            while((line=reader.ReadLine())!=null)
            {
                Test(line.Length<=8192,"длину строки OBJ.");
                int hash=line.IndexOf('#');
                if(hash>=0)line=line[..hash];
                string[] a=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(a.Length==0)continue;
                if(a[0]=="v")
                {
                    Test(a.Length>=4 && vertices.Count<Vertices,"вершины OBJ (до 80 000).");
                    var p=new Vector3(-Number(a[1]),Number(a[2]),Number(a[3]));
                    if(vertices.Count==0) bounds=new Bounds(p,Vector3.zero);else bounds.Encapsulate(p);
                    vertices.Add(p);
                }
                else if(a[0]=="f")
                {
                    Test(a.Length>=4 && a.Length<=129,"грани OBJ (до 128 углов).");
                    int first=Index(a[1]),prev=Index(a[2]);
                    for(int i=3;i<a.Length;i++)
                    {
                        int next=Index(a[i]);
                        if(Vector3.Cross(vertices[next]-vertices[first],vertices[prev]-vertices[first]).sqrMagnitude>1e-16f)
                        {
                            Test(faces.Count<Indices,"число треугольников OBJ (до 120 000).");
                            faces.Add(first);faces.Add(next);faces.Add(prev);
                        }
                        prev=next;
                    }
                }
            }
            Test(faces.Count>0,"геометрию OBJ. Не найдены грани f.");
            var pivot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            float longest=Math.Max(bounds.size.x,Math.Max(bounds.size.y,bounds.size.z));
            float k=longest>100 || longest<.1f?3/longest:1;
            for(int i=0;i<vertices.Count;i++)vertices[i]=(vertices[i]-pivot)*k;
            return new Geometry{name=Title(path),points=vertices.ToArray(),indices=faces.ToArray()};
        }
    }
}
