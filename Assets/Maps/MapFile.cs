using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Forest.Maps
{
    // V2 adds charge. V3 appends environment, embedded media and placement parameters.
    public static partial class MapFile
    {
        const int Limit=160*1024*1024, Magic=0x46544941, Version=4;
        static readonly Encoding Utf8 = new UTF8Encoding(false,true);
        public static string Folder => Path.Combine(Application.persistentDataPath,"Maps");
        public static string PathFor(Guid id) => Path.Combine(Folder,id.ToString("N")+".aitf");

        static void Require(bool ok,string field)
        {
            if(!ok) throw new InvalidDataException("Проверьте файл карты • "+field);
        }
        static bool Range(float v,float min,float max) => v>=min && v<=max;
        static void Header(MapData d)
        {
            Require(d.id!=Guid.Empty && !string.IsNullOrWhiteSpace(d.title) && d.title.Length<=48 &&
                !d.title.Any(char.IsControl),"название или идентификатор");
        }
        static void Size(MapData d)
        {
            Require(Range(d.width,100,800) && Range(d.length,100,800) && Range(d.ceiling,10,200),"размеры местности");
            Require(Range(d.wallHeight,5,120) && Range(d.wallOffset,-100,100) && Range(d.repeat,.25f,8),"стены");
            Require(d.tiles.Length==4 && d.tiles.All(t=>Range(t,.5f,50)),"масштаб текстур");
        }
        static void ImageSize(int w,int h,int max)
        {
            Require(w>=1 && h>=1 && w<=max && h<=max,"размер изображения");
        }
        public static void Check(MapData d)
        {
            Header(d);
            Size(d);
            CheckExtras(d);
            Require(d.phoneCharge>=0 && d.phoneCharge<=100,"начальный заряд телефона");
            Require(d.phoneMinute>=-1 && d.phoneMinute<24*60,"начальное время телефона");
            Require(d.trees.Count<=MapData.MaxTrees && d.objects.Count<=MapData.MaxMarkers,"число объектов");
            foreach(var t in d.trees)
                Require(Range(t.x,0,d.width) && Range(t.z,0,d.length) && Range(t.type,0,3) &&
                    Range(t.scale,.4f,2) && Range(t.angle,0,360),"дерево");
            foreach(var o in d.objects)
                Require(Range((int)o.kind,0,4) && Range(o.x,0,d.width) && Range(o.z,0,d.length) &&
                    Range(o.offset,-100,100) && (o.kind!=Kind.Start || o.offset==0) && Range(o.yaw,0,360) &&
                    Range(o.size.x,1,1000) && Range(o.size.z,1,1000) && Range(o.size.y,1,300) &&
                    Range(o.bars,0,5) && Range(o.priority,-100,100),"параметры зоны или старта");
            foreach(var p in d.walls.Append(d.icon).Append(d.chart))
            {
                if(p==null) continue;
                ImageSize(p.width,p.height,p==d.icon?384:2048);
                Require(p.rgb.Length==p.width*p.height*3,"данные изображения");
            }
        }

        static void PictureOut(BinaryWriter w,Picture image)
        {
            w.Write(image?.width??0);
            if(image==null) return;
            w.Write(image.height);
            w.Write(image.rgb);
        }
        static byte[] Bytes(BinaryReader r,int count)
        {
            var b=r.ReadBytes(count);
            Require(b.Length==count,"неполные данные");
            return b;
        }
        static Picture PictureIn(BinaryReader r,int max=2048)
        {
            int w=r.ReadInt32();
            if(w==0) return null;
            int h=r.ReadInt32();
            ImageSize(w,h,max);
            return new Picture{width=w,height=h,rgb=Bytes(r,w*h*3)};
        }

        static void Write(BinaryWriter w,MapData d)
        {
            w.Write(Magic);
            w.Write(Version);
            w.Write(d.id.ToByteArray());
            byte[] name=Utf8.GetBytes(d.title);
            w.Write(name.Length);
            w.Write(name);
            PictureOut(w,d.icon);
            w.Write(d.width); w.Write(d.length); w.Write(d.ceiling);
            w.Write(d.wallHeight); w.Write(d.wallOffset); w.Write(d.repeat);
            foreach(float tile in d.tiles) w.Write(tile);
            w.Write(d.stale);
            Require(d.heights.GetLength(0)==MapData.H && d.heights.GetLength(1)==MapData.H &&
                    d.paint.GetLength(0)==MapData.A && d.paint.GetLength(1)==MapData.A &&
                    d.paint.GetLength(2)==4 && d.details.Length==2,"сетки местности");
            foreach(float h in d.heights)
            {
                Require(Range(h,0,1),"высоты");
                w.Write(h);
            }
            for(int z=0;z<MapData.A;z++) for(int x=0;x<MapData.A;x++)
            {
                float sum=0;
                for(int k=0;k<4;k++)
                {
                    float a=d.paint[z,x,k];
                    Require(Range(a,0,1),"краска");
                    sum+=a;
                    w.Write(a);
                }
                Require(Range(sum,.999f,1.001f),"веса слоёв");
            }
            foreach(var layer in d.details)
            {
                Require(layer.GetLength(0)==MapData.D && layer.GetLength(1)==MapData.D,"сетка травы");
                foreach(int density in layer)
                {
                    Require(density>=0 && density<=16,"плотность травы");
                    w.Write((byte)density);
                }
            }
            w.Write(d.trees.Count);
            foreach(var t in d.trees)
            {
                w.Write(t.type); w.Write(t.x); w.Write(t.z); w.Write(t.scale); w.Write(t.angle);
            }
            w.Write(d.objects.Count);
            foreach(var o in d.objects)
            {
                w.Write((int)o.kind); w.Write(o.x); w.Write(o.z); w.Write(o.offset); w.Write(o.yaw);
                w.Write(o.size.x); w.Write(o.size.y); w.Write(o.size.z); w.Write(o.bars); w.Write(o.priority);
            }
            foreach(var image in d.walls) PictureOut(w,image);
            PictureOut(w,d.chart);
            w.Write((byte)d.phoneCharge);
            ExtrasOut(w,d);
            w.Write((short)d.phoneMinute);
        }

        public static void Save(string path,MapData d)
        {
            Check(d);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536))
                using(var sha=SHA256.Create())
                {
                    using(var w=new BinaryWriter(file,Utf8,true)) Write(w,d);
                    Require(file.Length<=Limit-32,"размер файла больше 160 МиБ");
                    file.Position=0;
                    byte[] hash=sha.ComputeHash(file);
                    file.Write(hash,0,hash.Length);
                    file.Flush(true);
                }
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        public static MapData Load(string path,bool card=false,bool nameOnly=false)
        {
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            Require(file.Length>=64 && file.Length<=Limit,"размер файла");
            using var r=new BinaryReader(file,Utf8);
            Require(r.ReadInt32()==Magic,"это не AITF");
            int version=r.ReadInt32();
            Require(version>=1 && version<=Version,"неподдерживаемая версия AITF");
            Require(version>=3 || file.Length<=80*1024*1024,"размер карты старой версии");
            var d=new MapData{id=new Guid(Bytes(r,16))};
            int n=r.ReadInt32();
            Require(n>=1 && n<=192,"длина имени");
            d.title=Utf8.GetString(Bytes(r,n));
            Header(d);
            if(nameOnly) return d;
            d.icon=PictureIn(r,384);
            if(card) return d;
            d.width=r.ReadInt32(); d.length=r.ReadInt32(); d.ceiling=r.ReadInt32();
            d.wallHeight=r.ReadSingle(); d.wallOffset=r.ReadSingle(); d.repeat=r.ReadSingle();
            for(int i=0;i<4;i++) d.tiles[i]=r.ReadSingle();
            Size(d);
            d.stale=r.ReadBoolean();
            d.Allocate();
            for(int z=0;z<MapData.H;z++) for(int x=0;x<MapData.H;x++)
                Require(Range(d.heights[z,x]=r.ReadSingle(),0,1),"высоты");
            for(int z=0;z<MapData.A;z++) for(int x=0;x<MapData.A;x++)
            {
                float sum=0;
                for(int k=0;k<4;k++)
                {
                    float value=d.paint[z,x,k]=r.ReadSingle();
                    Require(Range(value,0,1),"краска");
                    sum+=value;
                }
                Require(Range(sum,.999f,1.001f),"веса слоёв");
            }
            foreach(var layer in d.details)
                for(int z=0;z<MapData.D;z++) for(int x=0;x<MapData.D;x++)
                    Require((layer[z,x]=r.ReadByte())<=16,"плотность травы");
            n=r.ReadInt32();
            Require(n>=0 && n<=MapData.MaxTrees,"число деревьев");
            for(int i=0;i<n;i++) d.trees.Add(new Pine{type=r.ReadInt32(),x=r.ReadSingle(),z=r.ReadSingle(),
                scale=r.ReadSingle(),angle=r.ReadSingle()});
            n=r.ReadInt32();
            Require(n>=0 && n<=MapData.MaxMarkers,"число объектов");
            for(int i=0;i<n;i++) d.objects.Add(new Marker{kind=(Kind)r.ReadInt32(),x=r.ReadSingle(),
                z=r.ReadSingle(),offset=r.ReadSingle(),yaw=r.ReadSingle(),
                size=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),bars=r.ReadInt32(),priority=r.ReadInt32()});
            for(int i=0;i<4;i++) d.walls[i]=PictureIn(r);
            d.chart=PictureIn(r);
            d.phoneCharge=version==1?100:r.ReadByte();
            if(version>=3)ExtrasIn(r,d);
            else Require(d.objects.All(o=>(int)o.kind<=2),"тип объекта старой версии");
            d.phoneMinute=version>=4?r.ReadInt16():-1;
            Require(file.Position==file.Length-32,"длина данных");
            Check(d);
            file.Position=0;
            using var sha=SHA256.Create();
            byte[] block=new byte[65536];
            while(file.Position<file.Length-32)
            {
                int count=file.Read(block,0,(int)Math.Min(block.Length,file.Length-32-file.Position));
                Require(count>0,"неполные данные");
                sha.TransformBlock(block,0,count,block,0);
            }
            sha.TransformFinalBlock(block,0,0);
            Require(sha.Hash.SequenceEqual(Bytes(r,32)),"контрольная сумма SHA-256 не совпадает");
            return d;
        }
    }
}
