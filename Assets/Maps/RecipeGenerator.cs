using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Forest.Maps
{
    // All operations work on plain map arrays. Unity objects and the aerial camera stay on the main thread.
    internal sealed class RecipeGenerator
    {
        const int N=MapData.H-1;
        readonly MapRecipe spec;
        readonly MapData map;
        readonly System.Random random;
        readonly float dx,dz,sx,sz;
        readonly float[,] cover=new float[N+1,N+1];
        readonly bool[,] road=new bool[N+1,N+1],wet=new bool[N+1,N+1],clear=new bool[N+1,N+1];
        readonly List<(Vector2 center,float radius)> reserved=new();
        readonly List<(Vector2 position,float yaw)> poles=new();
        int cost;
        float Rand()=>(float)random.NextDouble();
        float Noise(float x,float z,float span)=>PerlinNoise(sx+x/span,sz+z/span);
        int X(float x)=>Clamp(RoundToInt(x/dx),0,N);
        int Z(float z)=>Clamp(RoundToInt(z/dz),0,N);
        static Vector2 Pos(Marker m)=>new(m.x,m.z);

        public RecipeGenerator(MapRecipe recipe)
        {
            spec=recipe;
            map=new MapData{title=spec.name,width=spec.width,length=spec.length,phoneCharge=spec.charge,
                phoneMinute=spec.minute,weather=spec.weather,ceiling=Max(80,CeilToInt(spec.height)+45)};
            random=new System.Random(spec.seed);
            sx=Rand()*2048;sz=Rand()*2048;
            dx=(float)map.width/N;dz=(float)map.length/N;
        }
        public MapData Generate()
        {
            map.Allocate();
            Land();
            Water();
            Paths();
            Populate();
            FitSignals();
            Forest();
            MapFile.Check(map);
            if(!map.Safe(map.objects.Find(m=>m.kind==Kind.Start)))
                throw new InvalidDataException("Перенесите player.position на ровную площадку дальше от воды и эвакуации.");
            return map;
        }

        // Visit just the samples inside a feature's bounding rectangle, in world metres.
        void Rect(Vector2 c,float rx,float rz,Action<int,int,float,float> visit)
        {
            int right=X(c.x+rx),top=Z(c.y+rz),left=X(c.x-rx);
            for(int j=Z(c.y-rz);j<=top;j++)
            for(int i=left;i<=right;i++)visit(i,j,i*dx-c.x,j*dz-c.y);
        }
        void Soil(int i,int j,int layer)
        {
            if(i==N || j==N)return;
            for(int l=0;l<4;l++)map.paint[j,i,l]=l==layer?1:0;
        }
        void Land()
        {
            float span=Max(55,Min(map.width,map.length)*.32f);
            for(int j=0;j<=N;j++)
            for(int i=0;i<=N;i++)
            {
                float x=i*dx,z=j*dz;
                float slope=Noise(x,z,span);
                float details=Noise(x,z,span*.42f)*.7f+Noise(x,z,span*.15f)*.3f;
                float h=Clamp01(Lerp(slope,details,spec.roughness*.48f));
                map.heights[j,i]=(18+h*spec.height)/map.ceiling;
                cover[j,i]=spec.density;
                if(i==N || j==N)continue;
                float meadow=SmoothStep(0,1,(Noise(x,z,22)-.3f)*2.5f);
                map.paint[j,i,0]=1-meadow;
                map.paint[j,i,1]=meadow;
            }
            foreach(var patch in spec.patches)
                Rect(patch.center,patch.radius,patch.radius,(i,j,x,z)=>{
                    if(x*x+z*z<=patch.radius*patch.radius)cover[j,i]=patch.density;
                });
            foreach(var m in spec.marshes)
            {
                float level=map.Ground(m.center.x,m.center.y)-m.depth;
                Rect(m.center,m.radius,m.radius,(i,j,x,z)=>{
                    float d=Sqrt(x*x+z*z)/m.radius;
                    if(d>=1)return;
                    float target=(level+Noise(x,z,7)*.4f)/map.ceiling;
                    map.heights[j,i]=Lerp(target,map.heights[j,i],SmoothStep(0,1,d*d));
                    cover[j,i]*=.16f;
                    if(d<.84f)Soil(i,j,1);
                });
            }
        }
        void Water()
        {
            foreach(var lake in spec.lakes)
            {
                var c=lake.center;
                var r=lake.radius;
                float surface=Max(16,map.Ground(c.x,c.y)-1);
                // Blend out radially. Keep the corners of Unity's rectangular water plane buried.
                Rect(c,r.x*1.6f,r.y*1.6f,(i,j,x,z)=>{
                    if(wet[j,i])return;
                    if(Abs(x)>r.x || Abs(z)>r.y)
                    {
                        foreach(var other in spec.lakes)
                            if(other.center!=c && Abs(i*dx-other.center.x)<=other.radius.x+1 &&
                               Abs(j*dz-other.center.y)<=other.radius.y+1)return;
                    }
                    float d=Sqrt(x*x/(r.x*r.x)+z*z/(r.y*r.y));
                    float shore=.89f-lake.irregularity*.24f*Clamp01(Noise(x,z,Min(r.x,r.y)*.45f));
                    float depth=lake.depth*SmoothStep(0,1,(shore-d)*2);
                    float bank=SmoothStep(0,1,(d-shore)*10);
                    float y=surface+bank*1.35f-depth;
                    float natural=map.heights[j,i]*map.ceiling;
                    float blend=SmoothStep(0,1,(d-shore-.045f)/.46f);
                    float outside=Max(Abs(x)-r.x,Abs(z)-r.y);
                    float land=Lerp(Max(surface+.7f,natural),natural,SmoothStep(0,1,(outside-1)/8));
                    map.heights[j,i]=Lerp(y,land,blend)/map.ceiling;
                    if(d<shore+.08f){Soil(i,j,2);clear[j,i]=true;wet[j,i]=true;}
                });
                Model(0,c,0,new Vector3(2*r.x,1,2*r.y),surface-map.Ground(c.x,c.y));
            }
        }

        // Round polyline corners by cutting each segment at 1/4 and 3/4, retaining both endpoints.
        static List<Vector2> Smooth(Vector2[] input)
        {
            var line=new List<Vector2>(input);
            for(int n=0;n<2 && line.Count>2;n++)
            {
                var next=new List<Vector2>{line[0]};
                for(int i=1;i<line.Count;i++)
                {
                    next.Add(Vector2.Lerp(line[i-1],line[i],.25f));
                    next.Add(Vector2.Lerp(line[i-1],line[i],.75f));
                }
                next.Add(line[^1]);
                line=next;
            }
            return line;
        }
        void Paths()
        {
            long samples=0;
            foreach(var path in spec.roads)
            {
                var line=Smooth(path.points);
                float half=path.width/2,pad=half+1.6f;
                float next=0;
                for(int k=1;k<line.Count;k++)
                {
                    Vector2 a=line[k-1],b=line[k],delta=b-a;
                    float len=delta.magnitude;
                    if(len<.01f)continue;
                    Vector2 dir=delta/len;
                    if(path.spacing>0)
                    {
                        for(;next<=len;next+=path.spacing)
                        {
                            var p=a+dir*next+new Vector2(dir.y,-dir.x)*path.offset;
                            if(p.x>=1 && p.x<=map.width-1 && p.y>=1 && p.y<=map.length-1)
                                poles.Add((p,Repeat(Atan2(dir.x,dir.y)*Rad2Deg,360)));
                            if(poles.Count>256)throw new InvalidDataException("Слишком много столбов. Увеличьте powerPoles.spacing.");
                        }
                        next-=len;
                    }
                    // Bound work even for a generated zigzag running across the whole map.
                    int steps=CeilToInt(len/Max(12,pad*2));
                    for(int step=0;step<steps;step++)
                    {
                        var mid=a+delta*((step+.5f)/steps);
                        float rx=Abs(delta.x)/(2*steps)+pad,rz=Abs(delta.y)/(2*steps)+pad;
                        samples+=(long)(2*rx/dx+3)*(long)(2*rz/dz+3);
                        if(samples>12000000)throw new InvalidDataException("Слишком густая сеть дорог. Сократите длину или ширину дорог.");
                        Rect(mid,rx,rz,(i,j,x,z)=>{
                            if(wet[j,i])return;
                            var q=new Vector2(i*dx-a.x,j*dz-a.y);
                            float dist=(q-dir*Clamp(Vector2.Dot(q,dir),0,len)).sqrMagnitude;
                            if(dist>pad*pad)return;
                            road[j,i]=true;
                            clear[j,i]=true;
                            if(dist<=half*half)Soil(i,j,path.soil);
                        });
                    }
                }
            }
        }

        void AddModel(Marker m)
        {
            cost+=m.asset==2?8:1;
            if(cost>256)throw new InvalidDataException("Слишком много объектов. Лимит 256, пикап считается за 8.");
            map.objects.Add(m);
        }
        void Model(int asset,Vector2 p,float yaw,Vector3 size,float offset=0)
        {
            AddModel(new Marker{kind=Kind.Model,asset=asset,x=p.x,z=p.y,scale=1,yaw=yaw,size=size,offset=offset});
        }
        bool Space(Vector2 p,float r)
        {
            foreach(var (center,radius) in reserved)
                if((p-center).sqrMagnitude<(r+radius)*(r+radius))return false;
            return true;
        }
        bool Shore(Vector2 p,float r)
        {
            foreach(var lake in spec.lakes)
            {
                var d=p-lake.center;
                if(Abs(d.x)<lake.radius.x+r && Abs(d.y)<lake.radius.y+r)return true;
            }
            return false;
        }
        void Pad(Vector2 p,float radius,bool level)
        {
            reserved.Add((p,radius));
            float target=map.Ground(p.x,p.y)/map.ceiling,outer=radius+Max(3,radius*.5f);
            Rect(p,outer,outer,(i,j,x,z)=>{
                float d=Sqrt(x*x+z*z);
                if(d>outer || wet[j,i])return;
                if(d<=radius)clear[j,i]=true;
                if(level)map.heights[j,i]=Lerp(target,map.heights[j,i],SmoothStep(0,1,(d-radius)/(outer-radius)));
            });
        }
        void Populate()
        {
            var start=Pos(spec.markers[0]);
            var exit=Pos(spec.markers[1]);
            if(Shore(start,4) || Shore(exit,4))
                throw new InvalidDataException("Перенесите player.position и evacuation.position хотя бы на 4 м за границы прямоугольников озёр.");
            foreach(var m in spec.markers)
            {
                var p=Pos(m);
                if(m.kind!=Kind.Model){map.objects.Add(m);continue;}
                float r=(m.asset switch {1=>7,2=>4,3=>3,6=>.6f,_=>1.5f})*m.scale;
                if(!m.intangible && (Vector2.Distance(p,start)<r+2 || Vector2.Distance(p,exit)<r+2))
                    throw new InvalidDataException("Отодвиньте объекты от старта и центра эвакуации.");
                AddModel(m);
                Pad(p,Min(45,r+1),m.asset==1 && !Shore(p,r+1));
            }
            Pad(exit,Min(18,spec.markers[1].size.x*.5f+1),true);
            Pad(start,4,true);
            foreach(var v in spec.villages)
            {
                int placed=0;
                float angle=Rand()*2*PI;
                for(int attempt=0;attempt<400 && placed<v.houses;attempt++)
                {
                    float t=angle+attempt*2.399963f;
                    var p=v.center+new Vector2(Cos(t),Sin(t))*(attempt<v.houses?v.radius*.7f:Sqrt(Rand())*v.radius);
                    if(p.x<8 || p.x>map.width-8 || p.y<8 || p.y>map.length-8 || Shore(p,9) || !Space(p,8))continue;
                    bool onRoad=false;
                    Rect(p,6,6,(i,j,x,z)=>onRoad|=road[j,i]);
                    if(onRoad)continue;
                    Pad(p,8,true);
                    Model(1,p,Repeat(270-t*Rad2Deg,360),Vector3.one);
                    placed++;
                }
                if(placed<v.houses)throw new InvalidDataException("В деревне не хватает места. Увеличьте villages.radius, уменьшите houses или перенесите центр дальше от воды и дорог.");
            }
            foreach(var pole in poles)
            {
                var p=pole.position;
                if(!Space(p,1) || wet[Z(p.y),X(p.x)])continue;
                Model(6,p,pole.yaw,Vector3.one);
                Pad(p,1.8f,false);
            }
        }
        void FitSignals()
        {
            // Leave room for the handheld receiver at both the lowest and highest point.
            float low=map.ceiling,high=0;
            foreach(float h in map.heights)
            {
                low=Min(low,h*map.ceiling);
                high=Max(high,h*map.ceiling);
            }
            for(int i=0;i<map.objects.Count;i++)
            {
                var zone=map.objects[i];
                if(zone.kind!=Kind.Signal)continue;
                zone.offset=Max(-100,low-map.Ground(zone.x,zone.z)-4);
                zone.size.y=high-low+12;
                map.objects[i]=zone;
            }
        }
        void Forest()
        {
            // One jittered candidate per cell prevents clumps of overlapping trunks.
            int nx=CeilToInt(map.width/5.7f),nz=CeilToInt(map.length/5.7f);
            for(int j=0;j<nz;j++)
            for(int i=0;i<nx;i++)
            {
                float x=(i+.18f+Rand()*.64f)*map.width/nx;
                float z=(j+.18f+Rand()*.64f)*map.length/nz;
                if(clear[Z(z),X(x)] || Rand()>=cover[Z(z),X(x)]*(.6f+.8f*Noise(x,z,35)))continue;
                map.trees.Add(new Pine{x=x,z=z,type=Rand()<.08f?3:random.Next(3),angle=Rand()*360,scale=.78f+Rand()*.5f});
            }
            for(int j=0;j<MapData.D;j++)
            for(int i=0;i<MapData.D;i++)
            {
                int x=2*i+1,z=2*j+1;
                if(clear[z,x])continue;
                float amount=spec.grass*Clamp01(Noise(x*dx,z*dz,15)*1.3f);
                map.details[0][j,i]=RoundToInt(7*amount);
                map.details[1][j,i]=RoundToInt(4*amount*Rand());
            }
        }
    }
}
