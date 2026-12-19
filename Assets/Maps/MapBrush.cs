using System;
using System.Collections.Generic;
using UnityEngine;
using Random=UnityEngine.Random;

namespace Forest.Maps
{
    internal enum Tool { Raise, Lower, Smooth, Flatten, Level, Sample, Paint, Tree, Forest, ClearTrees,
        Grass, Mow, Select, Start, Signal, Exit, Model, Speaker, Walls, Light }

    // A command swaps its saved state with the current one, so redo needs no second copy.
    internal sealed class History
    {
        readonly List<(Action swap,int cost)> steps=new();
        int cursor,bytes;
        public void Add(Action swap,int cost=4096)
        {
            while(steps.Count>cursor)
            {
                bytes-=steps[cursor].cost;
                steps.RemoveAt(cursor);
            }
            steps.Add((swap,cost));
            bytes+=cost;
            cursor++;
            while(cursor>1 && (cursor>64 || bytes>48*1024*1024))
            {
                bytes-=steps[0].cost;
                steps.RemoveAt(0);
                cursor--;
            }
        }
        public bool Move(bool redo)
        {
            if(redo ? cursor>=steps.Count : cursor==0) return false;
            steps[redo?cursor++:--cursor].swap();
            return true;
        }
    }

    internal sealed class MapBrush
    {
        const int Tile=32;
        readonly MapWorld world;
        readonly MapData map;
        public Tool tool;
        public int soil,grass;
        public float radius=12, strength=.55f, softness=.5f, level=10, spacing=3, min=.8f,max=1.2f,density=6;
        public bool square;
        public int species=1;
        Dictionary<int,byte[]> saved;
        List<Pine> oldTrees;
        readonly Dictionary<Vector2Int,List<Vector2>> cells=new();
        float flat,quota,refresh;
        bool before,treesChanged;
        readonly float[,] heightBlock=new float[Tile,Tile];
        readonly float[,,] paintBlock=new float[Tile,Tile,4];
        readonly int[,] grassBlock=new int[Tile,Tile];
        public MapBrush(MapWorld w) { world=w; map=w.map; }
        bool Trees => tool>=Tool.Tree && tool<=Tool.ClearTrees;
        bool Sculpt => tool<=Tool.Level;

        Vector2Int Cell(float x,float z) => new((int)(x/spacing),(int)(z/spacing));
        void Index(float x,float z)
        {
            var key=Cell(x,z);
            if(!cells.TryGetValue(key,out var list)) cells[key]=list=new List<Vector2>();
            list.Add(new Vector2(x,z));
        }
        bool Close(float x,float z)
        {
            var c=Cell(x,z);
            for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++)
                if(cells.TryGetValue(c+new Vector2Int(i,j),out var list))
                    foreach(var p in list) if((p-new Vector2(x,z)).sqrMagnitude<spacing*spacing) return true;
            return false;
        }
        public void Begin(Vector3 p)
        {
            before=map.stale;
            flat=p.y;
            saved=new Dictionary<int,byte[]>();
            quota=1;
            treesChanged=false;
            if(Trees)
            {
                oldTrees=new List<Pine>(map.trees);
                cells.Clear();
                foreach(var t in map.trees) Index(t.x,t.z);
            }
        }

        float Distance(float dx,float dz) => square?Mathf.Max(Mathf.Abs(dx),Mathf.Abs(dz)):Mathf.Sqrt(dx*dx+dz*dz);
        void Plant(Vector3 p,float dt)
        {
            int count=map.trees.Count;
            if(tool==Tool.ClearTrees)
                map.trees.RemoveAll(t=>Distance(t.x-p.x,t.z-p.z)<=radius);
            else
            {
                if(tool==Tool.Forest) quota+=dt*density*radius*radius*.07f;
                int tries=Math.Min((int)quota,300);
                quota-=Mathf.Floor(quota);
                for(int i=0;i<tries && map.trees.Count<MapData.MaxTrees;i++)
                {
                    Vector2 delta=tool==Tool.Tree?Vector2.zero:
                        (square?new Vector2(Random.Range(-1f,1f),Random.Range(-1f,1f)):Random.insideUnitCircle)*radius;
                    float x=p.x+delta.x,z=p.z+delta.y;
                    if(x<0 || z<0 || x>=map.width || z>=map.length || Close(x,z)) continue;
                    int type;
                    do type=Random.Range(0,4); while((species&(1<<type))==0);
                    map.trees.Add(new Pine{x=x,z=z,type=type,scale=Random.Range(min,max),angle=Random.value*360});
                    Index(x,z);
                }
            }
            if(count==map.trees.Count) return;
            treesChanged=true;
            if(Time.unscaledTime>=refresh)
            {
                world.RefreshTrees();
                refresh=Time.unscaledTime+.15f;
            }
        }

        // Copy contiguous rows, including all weights of a painted pixel.
        static void Transfer(Array grid,int x,int z,Array block,bool restore)
        {
            int stride=grid.GetLength(1), unit=grid.Rank==3?16:4;
            int width=Math.Min(Tile,stride-x),height=Math.Min(Tile,stride-z);
            for(int j=0;j<height;j++)
            {
                int a=((z+j)*stride+x)*unit,b=j*Tile*unit;
                if(restore) Buffer.BlockCopy(block,b,grid,a,width*unit);
                else Buffer.BlockCopy(grid,a,block,b,width*unit);
            }
        }

        Array Grid => Sculpt?map.heights:tool==Tool.Paint?map.paint:map.details[grass];
        public void Apply(Vector3 p,float dt,bool fill=false)
        {
            if(Trees) { Plant(p,dt); return; }
            var grid=Grid;
            int n=grid.GetLength(0);
            float sx=map.width/(float)(n-1),sz=map.length/(float)(n-1);
            int x0=fill?0:Math.Max(0,(int)((p.x-radius)/sx)/Tile*Tile);
            int z0=fill?0:Math.Max(0,(int)((p.z-radius)/sz)/Tile*Tile);
            int x1=fill?n-1:Math.Min(n-1,(int)((p.x+radius)/sx));
            int z1=fill?n-1:Math.Min(n-1,(int)((p.z+radius)/sz));
            var h=map.heights;
            for(int z=z0;z<=z1;z+=Tile) for(int x=x0;x<=x1;x+=Tile)
            {
                int key=z*n+x;
                if(!saved.ContainsKey(key))
                {
                    var bytes=new byte[Tile*Tile*(grid.Rank==3?16:4)];
                    Transfer(grid,x,z,bytes,false);
                    saved.Add(key,bytes);
                }
                // Edge tiles on the 513-sample heightmap have a single row/column.
                float[,] patch=heightBlock;
                if(Sculpt && (x+Tile>n || z+Tile>n)) patch=new float[Math.Min(Tile,n-z),Math.Min(Tile,n-x)];
                for(int j=z;j<Math.Min(z+Tile,n);j++) for(int i=x;i<Math.Min(x+Tile,n);i++)
                {
                    float d=fill?0:Distance(i*sx-p.x,j*sz-p.z)/radius;
                    float f=d>1?0:Mathf.Clamp01((1-d)/Mathf.Max(.001f,softness));
                    float power=f*strength*dt;
                    float blend=fill?1:1-Mathf.Exp(-power*8);
                    if(Sculpt)
                    {
                        float v=h[j,i];
                        if(tool==Tool.Raise || tool==Tool.Lower)
                            v=Mathf.Clamp01(v+(tool==Tool.Raise?1:-1)*power*9/map.ceiling);
                        else if(tool==Tool.Smooth)
                        {
                            float mean=(h[j,Math.Max(i-1,0)]+h[j,Math.Min(i+1,n-1)]+
                                h[Math.Max(j-1,0),i]+h[Math.Min(j+1,n-1),i])*.25f;
                            v=Mathf.Lerp(v,mean,blend);
                        }
                        else
                        {
                            float target=(tool==Tool.Level?level:flat)/map.ceiling;
                            v=Mathf.MoveTowards(v,target,power*24/map.ceiling);
                        }
                        patch[j-z,i-x]=h[j,i]=Mathf.Clamp01(v);
                    }
                    else if(tool==Tool.Paint)
                    {
                        for(int k=0;k<4;k++) paintBlock[j-z,i-x,k]=map.paint[j,i,k]=
                            Mathf.Lerp(map.paint[j,i,k],soil==k?1:0,blend);
                    }
                    else
                    {
                        int v=map.details[grass][j,i];
                        float step=power*32;
                        int amount=(int)step+(step>0 && Random.value<step%1?1:0);
                        if(tool==Tool.Mow) v=Math.Max(0,v-amount);
                        else if(v<density) v=Math.Min((int)density,v+amount);
                        grassBlock[j-z,i-x]=map.details[grass][j,i]=v;
                    }
                }
                if(Sculpt) world.data.SetHeightsDelayLOD(x,z,patch);
                else if(tool==Tool.Paint) world.data.SetAlphamaps(x,z,paintBlock);
                else world.data.SetDetailLayer(x,z,grass,grassBlock);
            }
        }
        public bool End(History history)
        {
            if(!treesChanged && saved.Count==0) return false;
            bool stale=before;
            map.stale=true;
            if(Trees)
            {
                var old=oldTrees;
                oldTrees=null;
                world.RefreshTrees();
                history.Add(()=>{
                    (map.trees,old)=(old,map.trees);
                    (map.stale,stale)=(stale,map.stale);
                    world.RefreshTrees();
                },(old.Count+map.trees.Count)*20);
                return true;
            }
            var grid=Grid;
            int n=grid.GetLength(0),layer=grass;
            var blocks=saved;
            saved=null;
            void Sync()
            {
                if(n!=MapData.H) return;
                world.data.SyncHeightmap();
                world.RefreshTrees();
                world.RefreshWalls();
            }
            Sync();
            int size=Tile*Tile*(grid.Rank==3?16:4);
            history.Add(()=>{
                var temp=new byte[size];
                foreach(var entry in blocks)
                {
                    int x=entry.Key%n,z=entry.Key/n;
                    Transfer(grid,x,z,temp,false);
                    Transfer(grid,x,z,entry.Value,true);
                    Buffer.BlockCopy(temp,0,entry.Value,0,size);
                }
                (map.stale,stale)=(stale,map.stale);
                if(n==MapData.H) world.data.SetHeights(0,0,map.heights);
                else if(n==MapData.A) world.data.SetAlphamaps(0,0,map.paint);
                else world.data.SetDetailLayer(0,0,layer,map.details[layer]);
                Sync();
            },size*blocks.Count);
            return true;
        }
    }
}
