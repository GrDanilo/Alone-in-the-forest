using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Forest.Phone;

namespace Forest.Maps
{
    // One owner for runtime-only Unity assets. Never modify catalogue assets.
    public sealed partial class MapWorld : MonoBehaviour
    {
        public Terrain terrain;
        public TerrainData data;
        public TerrainCollider surface;
        public ForestCatalog catalog;
        public MapData map;
        public const int Helpers=29, Walls=28;
        readonly List<Object> owned=new();
        readonly Mesh[] meshes=new Mesh[4];
        readonly Material[] materials=new Material[4];
        readonly Texture2D[] images=new Texture2D[4];
        readonly Picture[] sources=new Picture[4];
        TerrainLayer[] layers;

        public T Own<T>(T asset) where T:Object { owned.Add(asset); return asset; }
        static void Release(Object item) { if(Application.isPlaying) Destroy(item); else DestroyImmediate(item); }
        void OnDestroy()
        {
            if(texture) Release(texture);
            foreach(var asset in owned) if(asset) Release(asset);
            foreach(var texture in images) if(texture) Release(texture);
        }
        public GameObject Child(string label,int layer=0)
        {
            var go=new GameObject(label){layer=layer};
            go.transform.SetParent(transform,false);
            return go;
        }

        public void Build(MapData document,ForestCatalog resources)
        {
            map=document;
            scenery=SceneryCatalog.Load();
            if(!scenery)throw new System.IO.InvalidDataException("Каталог окружения недоступен.");
            water=Own(new Material(scenery.water));
            catalog=resources;
            data=Own(new TerrainData());
            data.heightmapResolution=MapData.H;
            data.size=new Vector3(map.width,map.ceiling,map.length);
            data.SetHeights(0,0,map.heights);
            data.alphamapResolution=MapData.A;
            layers=new TerrainLayer[4];
            for(int i=0;i<4;i++)
            {
                var layer=layers[i]=Own(Instantiate(catalog.ground));
                layer.diffuseTexture=catalog.soils[Mathf.Min(i,2)];
                if(i==3) layer.diffuseRemapMax=new Vector4(.38f,.31f,.24f,1);
            }
            Tiles();
            data.SetAlphamaps(0,0,map.paint);
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.SetDetailResolution(MapData.D,16);
            data.detailPrototypes=new[]{Grass(.25f,.6f,Color.white),Grass(.6f,1.1f,new Color(1,.82f,.47f))};
            for(int i=0;i<2;i++) data.SetDetailLayer(0,0,i,map.details[i]);
            var go=Terrain.CreateTerrainGameObject(data);
            go.transform.SetParent(transform,false);
            terrain=go.GetComponent<Terrain>();
            surface=go.GetComponent<TerrainCollider>();
            terrain.materialTemplate=catalog.terrain;
            // Use the same Terrain/Lit variant that SampleScene keeps in the player.
            terrain.drawInstanced=false;
            terrain.treeDistance=500;
            terrain.treeBillboardDistance=120;
            terrain.treeCrossFadeLength=12;
            terrain.detailObjectDistance=65;
            terrain.heightmapPixelError=4;
            RefreshTrees();
            for(int i=0;i<4;i++)
            {
                var side=Child("Опушка "+i,Walls);
                meshes[i]=Own(new Mesh());
                side.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                var renderer=side.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.sharedMaterial=materials[i]=Own(new Material(catalog.wall));
            }
            RefreshWalls();
            SyncItems();
        }

        DetailPrototype Grass(float min,float max,Color tint) => new()
        {
            prototypeTexture=catalog.grass, renderMode=DetailRenderMode.GrassBillboard,
            minWidth=min,maxWidth=max,minHeight=min,maxHeight=max,
            healthyColor=tint,dryColor=tint*.8f,noiseSpread=.3f
        };

        public void Tiles()
        {
            for(int i=0;i<layers.Length;i++) layers[i].tileSize=Vector2.one*map.tiles[i];
            data.terrainLayers=layers;
            data.SetBaseMapDirty();
        }

        TreeInstance[] instances;
        public void RefreshTrees()
        {
            // Unity 6000.2 can crash in TerrainCollider.CreateTrees with prototypes
            // and zero instances. Keep the physics shape detached during this transition.
            if(map.trees.Count==0)
            {
                if(data.treeInstanceCount==0) return;
                surface.enabled=false;
                data.SetTreeInstances(System.Array.Empty<TreeInstance>(),false);
                data.treePrototypes=System.Array.Empty<TreePrototype>();
                surface.enabled=true;
                return;
            }
            bool first=data.treeInstanceCount==0;
            if(first)
            {
                surface.enabled=false;
                data.treePrototypes=catalog.trees.Select(t=>new TreePrototype{prefab=t}).ToArray();
            }
            if(instances==null || instances.Length!=map.trees.Count) instances=new TreeInstance[map.trees.Count];
            for(int i=0;i<instances.Length;i++)
            {
                var t=map.trees[i];
                instances[i]=new TreeInstance{position=new Vector3(Mathf.Min(.999999f,t.x/map.width),0,
                    Mathf.Min(.999999f,t.z/map.length)),prototypeIndex=t.type,rotation=t.angle*Mathf.Deg2Rad,
                    widthScale=t.scale,heightScale=t.scale,color=Color.white,lightmapColor=Color.white};
            }
            data.SetTreeInstances(instances,true);
            if(first) surface.enabled=true;
        }

        // Match both endpoints and follow the terrain along each edge.
        public void RefreshWalls()
        {
            var corners=new[]{new Vector3(0,0,map.length),new Vector3(map.width,0,map.length),
                new Vector3(map.width,0,0),Vector3.zero};
            for(int i=0;i<4;i++)
            {
                if(sources[i]!=map.walls[i])
                {
                    if(images[i]) Release(images[i]);
                    sources[i]=map.walls[i];
                    images[i]=sources[i]?.Texture(true);
                }
                var texture=images[i]?images[i]:catalog.forest;
                materials[i].mainTexture=texture;
                Vector3 a=corners[i], b=corners[(i+1)%4];
                float repeats=Mathf.Max(1,Mathf.Round(Vector3.Distance(a,b)*texture.height*map.repeat/(texture.width*map.wallHeight)));
                const int N=MapData.H;
                var vertices=new Vector3[N*2];
                var uv=new Vector2[N*2];
                var triangles=new int[(N-1)*6];
                for(int j=0;j<N;j++)
                {
                    float f=j/(N-1f);
                    var p=Vector3.Lerp(a,b,f);
                    p.y=map.Ground(p.x,p.z)+map.wallOffset;
                    int k=2*j;
                    vertices[k]=p;
                    vertices[k+1]=p+Vector3.up*map.wallHeight;
                    uv[k]=new Vector2(repeats*f,0);
                    uv[k+1]=new Vector2(repeats*f,1);
                    if(j==N-1) break;
                    int n=j*6;
                    triangles[n]=k; triangles[n+1]=k+1; triangles[n+2]=k+2;
                    triangles[n+3]=k+1; triangles[n+4]=k+3; triangles[n+5]=k+2;
                }
                meshes[i].vertices=vertices;
                meshes[i].uv=uv;
                meshes[i].triangles=triangles;
                meshes[i].RecalculateNormals();
            }
        }

        GameObject Trigger(string label,Vector3 position,Vector3 size)
        {
            var go=Child(label);
            go.transform.position=position;
            var box=go.AddComponent<BoxCollider>();
            box.size=size;
            box.isTrigger=true;
            return go;
        }
        public void Zones()
        {
            foreach(var o in map.objects)
            {
                if(o.kind!=Kind.Signal && o.kind!=Kind.Exit) continue;
                var go=Trigger(o.kind.ToString(),o.Center(data.GetInterpolatedHeight(o.x/map.width,o.z/map.length)),o.size);
                go.transform.rotation=o.Rotation;
                if(o.kind==Kind.Signal)
                {
                    var zone=go.AddComponent<SignalZone>();
                    zone.priority=o.priority;
                    zone.strength=o.bars;
                }
                else go.AddComponent<EndOfGame>();
            }
            float w=map.width,h=map.length;
            foreach(float x in new[]{-3,w+3}) Trigger("Граница",new Vector3(x,80,h/2),new Vector3(6,500,h+12)).AddComponent<Death>();
            foreach(float z in new[]{-3,h+3}) Trigger("Граница",new Vector3(w/2,80,z),new Vector3(w+12,500,6)).AddComponent<Death>();
        }
    }
}

