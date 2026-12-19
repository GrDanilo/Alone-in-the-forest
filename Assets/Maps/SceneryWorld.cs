using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forest.Maps
{
    public sealed partial class MapWorld
    {
        sealed class Item
        {
            public GameObject node;
            public Kind kind;
            public int id;
            public Bounds bounds;
            public Collider[] solids;
            public AudioSource speaker;
        }
        readonly List<Item> items=new();
        readonly Dictionary<Geometry,Mesh> meshesByAsset=new();
        readonly Dictionary<Recording,AudioClip> clips=new();
        SceneryCatalog scenery;
        LakeReflection lake;
        Light sun;
        Material original,panorama;
        Picture loaded;
        Texture2D texture;
        public Marker[] starts;

        public void Lighting(Light source)
        {
            sun=source;
            original=RenderSettings.skybox;
            UpdateLight();
        }
        public void UpdateLight()
        {
            if(!sun)return;
            var e=map.weather;
            sun.transform.rotation=Quaternion.Euler(e.pitch,e.yaw,0);
            sun.intensity=e.intensity;
            sun.color=e.color;
            if(loaded!=e.panorama)
            {
                if(texture) Release(texture);
                loaded=e.panorama;
                if(loaded!=null)
                {
                    if(!panorama)panorama=Own(new Material(scenery.panorama));
                    texture=loaded.Texture();
                    texture.wrapModeU=TextureWrapMode.Repeat;
                    panorama.SetTexture("_MainTex",texture);
                }
            }
            RenderSettings.skybox=e.sky<0?panorama:e.sky==0?original:scenery.skies[e.sky-1];
            RefreshLake();
        }
        public void ResetSky()
        {
            if(sun)RenderSettings.skybox=original;
        }
        public void RefreshLake()
        {
            foreach(var item in items)
            {
                if(item==null || item.kind!=Kind.Model || item.id!=0)continue;
                if(!lake)lake=gameObject.AddComponent<LakeReflection>();
                lake.Refresh(item.node.transform.position);
                return;
            }
            if(lake)
            {
                // There may be another water placement later in this editing session.
                var probe=lake.GetComponentInChildren<ReflectionProbe>();
                if(probe)probe.enabled=false;
            }
        }
        public AudioClip Clip(int asset)
        {
            if(asset>=0)return scenery.sounds[asset];
            var a=map.audio[-1-asset];
            if(!clips.TryGetValue(a,out var clip))clips[a]=clip=Own(a.Clip());
            return clip;
        }
        Item Create(Marker m)
        {
            var item=new Item{kind=m.kind,id=m.asset};
            if(m.kind==Kind.Speaker)
            {
                item.node=Child("Звук");
                var a=item.speaker=item.node.AddComponent<AudioSource>();
                a.playOnAwake=false;
                a.loop=true;
                a.dopplerLevel=0;
                a.spatialBlend=1;
                a.rolloffMode=AudioRolloffMode.Linear;
                a.clip=Clip(m.asset);
                return item;
            }
            if(m.Water)
            {
                var plane=GameObject.CreatePrimitive(PrimitiveType.Plane);
                plane.name="Вода";
                plane.layer=4;
                plane.transform.SetParent(transform,false);
                var mesh=plane.GetComponent<Collider>();
                mesh.enabled=false;
                Release(mesh);
                var renderer=plane.GetComponent<Renderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.sharedMaterial=scenery.water;
                var floor=plane.AddComponent<BoxCollider>();
                floor.size=new Vector3(10,.2f,10);
                floor.center=Vector3.down*.6f;
                item.node=plane;
                item.solids=new Collider[]{floor};
                return item;
            }
            if(m.asset>0)
                item.node=Instantiate(scenery.props[m.asset-1],transform,false);
            else
            {
                var g=map.models[-1-m.asset];
                item.node=Child(g.name);
                if(!meshesByAsset.TryGetValue(g,out var mesh))meshesByAsset[g]=mesh=Own(g.Mesh());
                item.node.AddComponent<MeshFilter>().sharedMesh=mesh;
                item.node.AddComponent<MeshRenderer>().sharedMaterial=scenery.model;
                item.node.AddComponent<MeshCollider>().sharedMesh=mesh;
            }
            item.solids=item.node.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled).ToArray();
            var renderers=item.node.GetComponentsInChildren<Renderer>();
            item.bounds=renderers[0].bounds;
            foreach(var r in renderers)item.bounds.Encapsulate(r.bounds);
            item.bounds.center-=item.node.transform.position;
            return item;
        }
        public void SyncItems(bool training=false)
        {
            var objects=map.objects;
            while(items.Count<objects.Count)items.Add(null);
            for(int i=0;i<items.Count;i++)
            {
                var m=i<objects.Count?objects[i]:default;
                var item=items[i];
                if(item!=null && (item.kind!=m.kind || item.id!=m.asset))
                {
                    item.node.SetActive(false);
                    Release(item.node);
                    item=items[i]=null;
                }
                if(m.kind!=Kind.Model && m.kind!=Kind.Speaker)continue;
                if(item==null)item=items[i]=Create(m);
                var t=item.node.transform;
                t.position=m.Base(map.Ground(m.x,m.z));
                if(m.kind==Kind.Speaker)
                {
                    var a=item.speaker;
                    a.volume=m.volume;
                    a.minDistance=Mathf.Min(1,m.range*.1f);
                    a.maxDistance=m.range;
                    if(training && !a.isPlaying)a.Play();
                    continue;
                }
                t.rotation=m.Water?m.Rotation:Quaternion.Euler(m.pitch,m.yaw,m.roll);
                t.localScale=m.Water?new Vector3(m.size.x/10,1,m.size.z/10):Vector3.one*m.scale;
                foreach(var collider in item.solids)collider.enabled=!m.intangible;
            }
            if(items.Count>objects.Count)items.RemoveRange(objects.Count,items.Count-objects.Count);
        }
        public void ModelBox(int i,Transform box)
        {
            var item=items[i];
            var t=item.node.transform;
            if(map.objects[i].Water)
            {
                box.SetPositionAndRotation(t.position,t.rotation);
                box.localScale=new Vector3(map.objects[i].size.x,.12f,map.objects[i].size.z);
            }
            else
            {
                box.SetPositionAndRotation(t.TransformPoint(item.bounds.center),t.rotation);
                box.localScale=Vector3.Max(Vector3.one*.15f,item.bounds.size*map.objects[i].scale);
            }
        }
        public void CheckStarts()
        {
            Physics.SyncTransforms();
            starts=map.objects.Where(map.Safe).Where(s=>{
                Vector3 p=s.Base(map.Ground(s.x,s.z));
                foreach(var hit in Physics.OverlapCapsule(p+Vector3.up*.39f,p+Vector3.up*1.65f,.35f,~0,QueryTriggerInteraction.Ignore))
                    if(hit.transform.IsChildOf(transform) && hit!=surface)return false;
                foreach(var item in items)
                    if(item!=null && item.kind==Kind.Model && item.id<0 && item.solids[0].enabled &&
                        item.solids[0].bounds.Contains(p+Vector3.up))return false;
                return true;
            }).ToArray();
            if(starts.Length==0) throw new System.IO.InvalidDataException("Все старты перекрыты объектами. Перенесите старт на свободное место.");
        }
    }
}
