using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Forest.Maps
{
    public enum Kind { Start, Signal, Exit, Model, Speaker }

    public struct Marker
    {
        public Kind kind;
        public float x, z, offset, yaw;
        public Vector3 size;
        public int bars, priority;
        public int asset; // nonnegative catalogue entry or -1-index in the embedded list
        public float pitch,roll,scale,volume,range;
        public bool intangible;
        public bool Water=>kind==Kind.Model && asset==0;
        public bool Landmark=>kind==Kind.Exit || kind==Kind.Model;
        public Vector3 Base(float ground)=>new(x,ground+offset,z);
        public Vector3 Center(float ground) => new(x, ground + offset + (kind == Kind.Start ? 0 : size.y/2), z);
        public Quaternion Rotation => Quaternion.Euler(0,yaw,0);
    }

    public struct Pine
    {
        public float x, z, scale, angle;
        public int type;
    }

    // RGB24, bottom row first. The map reader never invokes an image codec.
    public sealed class Picture
    {
        public int width, height;
        public byte[] rgb;
        public Texture2D Texture(bool repeat=false)
        {
            var texture = new Texture2D(width,height,TextureFormat.RGB24,repeat);
            texture.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            texture.SetPixelData(rgb,0);
            texture.Apply(repeat,true);
            return texture;
        }
    }

    public sealed class MapData
    {
        public const int H=513, A=512, D=256, MaxTrees=20000, MaxMarkers=512;
        public Guid id = Guid.NewGuid();
        public string title = "Новый лес";
        public int width=500, length=500, ceiling=80;
        public int phoneCharge=100;
        public int phoneMinute=12*60; // Minutes since midnight. -1 follows the PC clock.
        public Weather weather=Weather.Day;
        public bool automaticChart;
        public readonly List<Recording> audio=new();
        public readonly List<Geometry> models=new();
        public float wallHeight=30, wallOffset=-3, repeat=1;
        public float[] tiles = {5,4,4,3};
        public Picture icon, chart;
        public Picture[] walls = new Picture[4];
        public bool stale;
        public float[,] heights;
        public float[,,] paint;
        public int[][,] details;
        public List<Pine> trees = new();
        public List<Marker> objects = new();

        public void Allocate(float level=0,int soil=0)
        {
            heights = new float[H,H];
            paint = new float[A,A,4];
            details = new[]{new int[D,D],new int[D,D]};
            for(int z=0;z<H;z++) for(int x=0;x<H;x++) heights[z,x]=level/ceiling;
            for(int z=0;z<A;z++) for(int x=0;x<A;x++) paint[z,x,soil]=1;
        }

        public float Ground(float x,float z)
        {
            float u=Mathf.Clamp01(x/width)*(H-1), v=Mathf.Clamp01(z/length)*(H-1);
            int i=Math.Min((int)u,H-2), j=Math.Min((int)v,H-2);
            return ceiling*Mathf.Lerp(Mathf.Lerp(heights[j,i],heights[j,i+1],u-i),
                Mathf.Lerp(heights[j+1,i],heights[j+1,i+1],u-i),v-j);
        }

        public bool Fits(Picture image) => image!=null && Math.Min(image.width,image.height)>=64 &&
            Math.Abs((double)image.width*length/(image.height*width)-1)<.015;

        public bool Safe(Marker start)
        {
            float x=start.x,z=start.z;
            if(start.kind!=Kind.Start || x<1 || z<1 || x>width-1 || z>length-1) return false;
            float y=Ground(x,z);
            for(int i=0;i<8;i++)
                if(Mathf.Abs(Ground(x+Mathf.Cos(i*Mathf.PI/4),z+Mathf.Sin(i*Mathf.PI/4))-y)>.6f) return false;
            foreach(var t in trees)
            {
                float r=.9f+t.scale*.65f;
                if((x-t.x)*(x-t.x)+(z-t.z)*(z-t.z)<r*r) return false;
            }
            foreach(var m in objects)
            {
                if(m.kind!=Kind.Exit) continue;
                var p=Quaternion.Inverse(m.Rotation)*new Vector3(x-m.x,0,z-m.z);
                if(Mathf.Abs(p.x)<m.size.x/2+1 && Mathf.Abs(p.z)<m.size.z/2+1) return false;
            }
            return true;
        }

        public List<string> Issues()
        {
            var errors=new List<string>();
            try { ForestCatalog.Load(); MapFile.Check(this); }
            catch(Exception e) { errors.Add(e.Message); return errors; }
            if(!objects.Any(Safe)) errors.Add("Нужен старт на ровном месте вдали от границы, деревьев и выхода.");
            if(!objects.Any(m=>m.kind==Kind.Exit && m.offset<=1.5f && m.offset+m.size.y>0))
                errors.Add("Добавьте зону эвакуации на уровне игрока.");
            if(!Fits(chart)) errors.Add("Подготовьте карту РПСР в пропорциях местности.");
            else if(stale) errors.Add("Местность изменилась. Обновите карту РПСР.");
            return errors;
        }
    }
}

