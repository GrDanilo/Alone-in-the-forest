using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Forest.Maps
{
    public sealed partial class MapDesk
    {
        const float ViewX=220,ViewY=124,ViewW=896,ViewH=648;
        Camera view;
        LineRenderer ring,forward,handleX,handleZ,corner;
        readonly List<Transform> visuals=new();
        Material[] colors;
        int selected=-1;
        bool stroke,moving,look,pan;
        bool zonesVisible=true;
        Mesh crowns;
        GameObject canopy;
        readonly List<Vector3> crownVertices=new();
        readonly List<int> crownIndices=new();
        Vector3 orbit,angles,lastHit,grabOffset;
        Marker initial;
        int axis;
        float speed=35;
        bool Selected => selected>=0 && selected<map.objects.Count;

        void Edit(MapData document,bool changed)=>OpenDocument(document,changed,true);
        void OpenDocument(MapData document,bool changed,bool showZones)
        {
            DisposeView();
            map=document; dirty=changed;
            prop=sound=0;
            catalog=ForestCatalog.Load();
            world=new GameObject("Мастерская").AddComponent<MapWorld>();
            world.Build(map,catalog);
            var sun=world.Child("Солнце").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.shadows=LightShadows.Soft;
            world.Lighting(sun);
            history=new History();
            brush=new MapBrush(world){level=Math.Min(map.ceiling,10)};
            view=Pictures.View(world.transform);
            view.targetTexture=world.Own(new RenderTexture(1344,972,24,RenderTextureFormat.ARGB32));
            view.aspect=ViewW/ViewH;
            float elevation=map.Ground(map.width*.5f,map.length*.5f);
            orbit=new Vector3(map.width/2f,Math.Max(elevation+map.length*.32f,
                map.Ground(map.width*.5f,map.length*.1f)+25),map.length*.1f);
            angles=new Vector3(Mathf.Atan2(orbit.y-elevation,map.length*.4f)*Mathf.Rad2Deg,0,0);
            view.transform.SetPositionAndRotation(orbit,Quaternion.Euler(angles));
            colors=new Material[10];
            for(int i=0;i<colors.Length;i++)
            {
                Color color=i<6?Color.Lerp(Color.red,Color.green,i/5f):i==6?Color.cyan:i==7?Color.magenta:i==9?new Color(.25f,.45f,1):Color.yellow;
                color.a=i>=6?.55f:.28f;
                colors[i]=world.Own(new Material(catalog.overlay){color=color});
            }
            ring=Line(Color.yellow,64,true);
            forward=Line(Color.yellow,5,false);
            handleX=Line(Color.red,2,false);
            handleZ=Line(Color.cyan,2,false);
            corner=Line(Color.white,4,true);
            selected=-1;
            zonesVisible=showZones;
            canopy=world.Child("Кроны на плане",MapWorld.Helpers);
            crowns=world.Own(new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32});
            crowns.MarkDynamic();
            canopy.AddComponent<MeshFilter>().sharedMesh=crowns;
            var renderer=canopy.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=world.Own(new Material(catalog.wall){color=new Color(.13f,.32f,.17f)});
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Plan();
            Markers();
            Message(changed?"Есть несохранённые изменения":"Карта открыта");
            Show(Page.Edit);
        }
        void DisposeView()
        {
            if(view) view.targetTexture=null;
            if(world) { world.ResetSky(); world.gameObject.SetActive(false); Destroy(world.gameObject); }
            world=null; view=null;
            visuals.Clear();
            moving=stroke=look=pan=false;
        }
        void ExitEditor()
        {
            if(stroke || moving) Finish();
            if(dirty) Ask("Выйти в библиотеку без сохранения изменений?",()=>Library(),()=>Show(Page.Edit));
            else Library(MapFile.PathFor(map.id));
        }
        void Undo(bool redo)
        {
            if(!history.Move(redo)) { Message("Нет доступных действий"); return; }
            selected=-1;
            Plan(); Markers(); world.RefreshLake(); Change(); Show(Page.Edit);
        }
        // A single mesh replaces edge-on tree billboards in the vertical view.
        void Plan()
        {
            canopy.SetActive(view.orthographic);
            if(!view.orthographic) return;
            crownVertices.Clear();
            crownIndices.Clear();
            foreach(var tree in map.trees)
            {
                var p=new Vector3(tree.x,map.Ground(tree.x,tree.z)+.32f,tree.z);
                float r=(tree.type==3?.7f:1.1f+.4f*tree.type)*tree.scale;
                int start=crownVertices.Count;
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4;
                    crownVertices.Add(p+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r));
                    if(i<2) continue;
                    crownIndices.Add(start); crownIndices.Add(start+i); crownIndices.Add(start+i-1);
                }
            }
            crowns.Clear();
            crowns.SetVertices(crownVertices);
            crowns.SetTriangles(crownIndices,0);
        }
        LineRenderer Line(Color color,int count,bool loop)
        {
            var line=world.Child("Манипулятор",MapWorld.Helpers).AddComponent<LineRenderer>();
            line.sharedMaterial=world.Own(new Material(catalog.wall){color=color});
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.positionCount=count;
            line.loop=loop;
            line.widthMultiplier=.2f;
            line.enabled=false;
            return line;
        }
        void Markers()
        {
            world.SyncItems();
            while(visuals.Count<map.objects.Count)
            {
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.layer=MapWorld.Helpers;
                cube.transform.SetParent(world.transform,false);
                cube.GetComponent<Collider>().enabled=false;
                cube.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                visuals.Add(cube.transform);
            }
            for(int i=0;i<visuals.Count;i++)
            {
                var t=visuals[i];
                t.gameObject.SetActive(zonesVisible && i<map.objects.Count);
                if(i>=map.objects.Count) continue;
                var m=map.objects[i];
                var renderer=t.GetComponent<Renderer>();
                renderer.enabled=m.kind!=Kind.Model || i==selected;
                if(m.kind==Kind.Model)
                {
                    world.ModelBox(i,t);
                    renderer.sharedMaterial=colors[8];
                    continue;
                }
                bool start=m.kind==Kind.Start;
                bool sound=m.kind==Kind.Speaker;
                float ground=map.Ground(m.x,m.z);
                t.SetPositionAndRotation(sound?m.Base(ground):m.Center(ground)+(start?Vector3.up*1.6f:Vector3.zero),m.Rotation);
                t.localScale=start?new Vector3(1.7f,3.2f,1.7f):m.size;
                renderer.sharedMaterial=colors[i==selected?8:start?6:sound?9:m.kind==Kind.Exit?7:m.bars];
            }
            Handles();
        }
        void Handles()
        {
            forward.enabled=handleX.enabled=handleZ.enabled=zonesVisible && Selected;
            corner.enabled=zonesVisible && Selected && (map.objects[selected].kind==Kind.Exit ||
                map.objects[selected].kind==Kind.Signal || map.objects[selected].Water);
            if(!zonesVisible || !Selected) return;
            var m=map.objects[selected];
            var p=visuals[selected].position+Vector3.up*(visuals[selected].localScale.y*.5f+.18f);
            float s=HandleLength(p);
            var dir=m.Rotation*Vector3.forward*s;
            var side=m.Rotation*Vector3.right*s*.18f;
            forward.SetPosition(0,p);
            forward.SetPosition(1,p+dir);
            forward.SetPosition(2,p+dir*.72f+side);
            forward.SetPosition(3,p+dir);
            forward.SetPosition(4,p+dir*.72f-side);
            handleX.SetPosition(0,p); handleX.SetPosition(1,p+Vector3.right*s*.62f);
            handleZ.SetPosition(0,p); handleZ.SetPosition(1,p+Vector3.forward*s*.62f);
            if(corner.enabled)
            {
                var c=ScaleHandle();
                float r=s*.09f;
                corner.widthMultiplier=s*.035f;
                corner.SetPosition(0,c+new Vector3(r,0,r));
                corner.SetPosition(1,c+new Vector3(-r,0,r));
                corner.SetPosition(2,c+new Vector3(-r,0,-r));
                corner.SetPosition(3,c+new Vector3(r,0,-r));
            }
            forward.widthMultiplier=handleX.widthMultiplier=handleZ.widthMultiplier=s*.043f;
        }
        Vector3 ScaleHandle() => visuals[selected].TransformPoint(new Vector3(.5f,.5f,.5f));
        float HandleLength(Vector3 p)=>Mathf.Max(4,(view.orthographic?view.orthographicSize*2:Vector3.Distance(p,view.transform.position))*.085f);
        void Top()
        {
            if(!view.orthographic)
            {
                orbit=view.transform.position;
                view.orthographic=true;
                view.orthographicSize=Mathf.Max(map.length/2f,map.width/(2*view.aspect))*1.04f;
                view.transform.SetPositionAndRotation(new Vector3(map.width*.5f,map.ceiling+120,map.length*.5f),Quaternion.Euler(90,0,0));
            }
            else
            {
                view.orthographic=false;
                view.transform.SetPositionAndRotation(orbit,Quaternion.Euler(angles));
            }
            Plan();
            Show(Page.Edit);
        }
        void Focus()
        {
            Vector3 p=Selected?visuals[selected].position:new Vector3(map.width/2f,map.ceiling*.5f,map.length/2f);
            float r=Selected?Mathf.Max(14,visuals[selected].localScale.magnitude):Math.Max(map.width,map.length)*.6f;
            if(view.orthographic)
            {
                view.orthographicSize=r;
                view.transform.position=new Vector3(p.x,map.ceiling+120,p.z);
            }
            else
            {
                angles.x=40;
                view.transform.rotation=Quaternion.Euler(angles);
                view.transform.position=p-view.transform.forward*r*1.5f;
            }
        }

        void CameraFrame(Mouse m,Keyboard k,bool inside)
        {
            var t=view.transform;
            if(m.rightButton.wasPressedThisFrame) look=inside && !view.orthographic;
            if(m.middleButton.wasPressedThisFrame) pan=inside;
            look&=m.rightButton.isPressed;
            pan&=m.middleButton.isPressed;
            var delta=m.delta.ReadValue();
            if(look)
            {
                angles.y+=delta.x*.16f; angles.x=Mathf.Clamp(angles.x-delta.y*.16f,-88,89);
                t.rotation=Quaternion.Euler(angles);
            }
            if(pan) t.position-=(t.right*delta.x+t.up*delta.y)*(view.orthographic?view.orthographicSize/360:.13f);
            float wheel=inside?Mathf.Sign(m.scroll.ReadValue().y):0;
            if(m.scroll.ReadValue().y==0) wheel=0;
            if(view.orthographic) view.orthographicSize=Mathf.Clamp(view.orthographicSize*Mathf.Pow(.84f,wheel),3,1000);
            else t.position+=t.forward*(wheel*speed*.3f);
            if(k==null) return;
            if(k.fKey.wasPressedThisFrame) Focus();
            float step=speed*Time.unscaledDeltaTime*(k.shiftKey.isPressed?4:1);
            var direction=t.right*(k.dKey.ReadValue()-k.aKey.ReadValue())+
                (view.orthographic?Vector3.forward:t.forward)*(k.wKey.ReadValue()-k.sKey.ReadValue());
            if(!view.orthographic) direction+=Vector3.up*(k.eKey.ReadValue()-k.qKey.ReadValue());
            t.position+=direction*step;
        }
        Vector2 Project(Vector3 point)
        {
            var pos=view.WorldToViewportPoint(point);
            return pos.z<0?new Vector2(-500,-500):new Vector2(ViewX+pos.x*ViewW,ViewY+(1-pos.y)*ViewH);
        }
        void EditFrame(Mouse m,Keyboard k)
        {
            if((stroke || moving) && !m.leftButton.isPressed) { Finish(); return; }
            if(!stroke && !moving && k!=null)
            {
                if(k.ctrlKey.isPressed)
                {
                    if(k.sKey.wasPressedThisFrame) { Save(); return; }
                    if(k.zKey.wasPressedThisFrame || k.yKey.wasPressedThisFrame) { Undo(k.yKey.wasPressedThisFrame); return; }
                    if(k.dKey.wasPressedThisFrame && Selected) { Duplicate(); return; }
                }
                if(k.deleteKey.wasPressedThisFrame && Selected) { Remove(); return; }
            }
            bool inside=mouse.x>=ViewX && mouse.x<ViewX+ViewW && mouse.y>=ViewY && mouse.y<ViewY+ViewH;
            CameraFrame(m,k,inside);
            Handles();
            ring.enabled=false;
            if(!inside || look || pan)
            {
                if(stroke || moving) Finish();
                return;
            }
            var ray=view.ViewportPointToRay(new Vector3((mouse.x-ViewX)/ViewW,1-(mouse.y-ViewY)/ViewH,0));
            if(!world.surface.Raycast(ray,out var hit,2500)) return;
            var p=hit.point;
            p.y=map.Ground(p.x,p.z);
            bool down=m.leftButton.wasPressedThisFrame;
            if(brush.tool>=Tool.Select)
            {
                if(down) Place(p,ray);
                else if(moving)
                {
                    var o=initial;
                    if(axis>=3)
                    {
                        var center=forward.GetPosition(0);
                        var plane=new Plane(Vector3.up,center);
                        if(!plane.Raycast(ray,out float distance)) return;
                        var delta=ray.GetPoint(distance)-center;
                        if(axis==3) o.yaw=Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360);
                        else
                        {
                            var half=Quaternion.Inverse(o.Rotation)*delta;
                            o.size.x=Mathf.Clamp(2*Mathf.Abs(half.x),1,map.width);
                            o.size.z=Mathf.Clamp(2*Mathf.Abs(half.z),1,map.length);
                        }
                    }
                    else
                    {
                        if(axis!=2) o.x=Mathf.Clamp(p.x+grabOffset.x,0,map.width);
                        if(axis!=1) o.z=Mathf.Clamp(p.z+grabOffset.z,0,map.length);
                    }
                    map.objects[selected]=o;
                    Markers();
                }
                return;
            }
            if(brush.tool==Tool.Sample)
            {
                if(down) { brush.level=p.y; brush.tool=Tool.Level; Show(Page.Edit); }
                return;
            }
            float radius=brush.tool==Tool.Tree?brush.spacing:brush.radius;
            ring.enabled=true;
            ring.widthMultiplier=HandleLength(p)*.021f;
            for(int i=0;i<64;i++)
            {
                float a=i*Mathf.PI/32,x=Mathf.Cos(a),z=Mathf.Sin(a);
                float factor=radius/(brush.square && brush.tool!=Tool.Tree?Mathf.Max(Mathf.Abs(x),Mathf.Abs(z)):1);
                var edge=p+new Vector3(x,0,z)*factor;
                edge.y=map.Ground(edge.x,edge.z)+.2f;
                ring.SetPosition(i,edge);
            }
            if(down) { brush.Begin(p); stroke=true; lastHit=p; }
            if(!stroke) return;
            int samples=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(lastHit,p)/Mathf.Max(.5f,radius*.45f)),1,16);
            float dt=Mathf.Min(.1f,Time.unscaledDeltaTime)/samples;
            for(int j=1;j<=samples;j++) brush.Apply(Vector3.Lerp(lastHit,p,j/(float)samples),dt);
            lastHit=p;
            if(brush.tool==Tool.Tree) Finish();
        }
        void Finish()
        {
            if(stroke && brush.End(history)) { Plan(); Markers(); world.RefreshLake(); Change(); }
            if(moving)
            {
                if(!initial.Equals(map.objects[selected])) Commit(initial);
                else Show(Page.Edit);
            }
            stroke=moving=false;
        }

        void Place(Vector3 p,Ray ray)
        {
            if(brush.tool==Tool.Walls || brush.tool==Tool.Light) return;
            if(!zonesVisible) { zonesVisible=true; Markers(); Show(Page.Edit); return; }
            if(brush.tool!=Tool.Select)
            {
                var kind=(Kind)(brush.tool-Tool.Start);
                if(kind==Kind.Model || kind==Kind.Speaker) { Add(SceneryAt(kind,p));return; }
                Add(new Marker{kind=kind,x=p.x,z=p.z,bars=3,size=kind==Kind.Signal?new Vector3(40,15,40):new Vector3(8,5,8)});
                return;
            }
            axis=0;
            if(Selected)
            {
                if(corner.enabled && Vector2.Distance(mouse,Project(ScaleHandle()))<10) axis=4;
                else if(Vector2.Distance(mouse,Project(forward.GetPosition(1)))<10) axis=3;
                else if(Vector2.Distance(mouse,Project(handleX.GetPosition(1)))<12) axis=1;
                else if(Vector2.Distance(mouse,Project(handleZ.GetPosition(1)))<12) axis=2;
            }
            if(axis==0)
            {
                selected=-1;
                float best=float.MaxValue;
                for(int i=0;i<map.objects.Count;i++)
                {
                    var t=visuals[i];
                    float dist=Vector2.Distance(Project(t.position),mouse);
                    var local=new Ray(t.InverseTransformPoint(ray.origin),t.InverseTransformVector(ray.direction));
                    if(dist<best && (dist<16 || new Bounds(Vector3.zero,Vector3.one).IntersectRay(local)))
                    { selected=i; best=dist; }
                }
            }
            if(Selected)
            {
                initial=map.objects[selected];
                grabOffset=new Vector3(initial.x,0,initial.z)-p;
                moving=true;
            }
            Markers(); Show(Page.Edit);
        }
        void RememberList(bool changesChart)
        {
            var list=new List<Marker>(map.objects);
            bool stale=map.stale;
            history.Add(()=>{
                (list,map.objects)=(map.objects,list);
                (stale,map.stale)=(map.stale,stale);
            },(map.objects.Count+1)*88);
            if(changesChart && map.automaticChart)map.stale=true;
        }
        void Add(Marker o)
        {
            if(map.objects.Count>=MapData.MaxMarkers) { Message("Достигнут лимит 512 объектов."); return; }
            if(o.kind==Kind.Speaker || o.kind==Kind.Model)
            {
                map.objects.Add(o);
                try { MapFile.Check(map); }
                finally { map.objects.RemoveAt(map.objects.Count-1); }
            }
            RememberList(o.Landmark);
            selected=map.objects.Count;
            map.objects.Add(o);
            brush.tool=Tool.Select;
            Markers(); world.RefreshLake(); Change(); Show(Page.Edit);
        }
        void Duplicate()
        {
            var o=map.objects[selected];
            o.x=o.x+4>map.width?o.x-4:o.x+4;
            Add(o);
        }
        void Remove()
        {
            RememberList(map.objects[selected].Landmark); map.objects.RemoveAt(selected); selected=-1;
            Markers(); world.RefreshLake(); Change(); Show(Page.Edit);
        }
        void Commit(Marker old)
        {
            int i=selected;
            if(old.Equals(map.objects[i])){Show(Page.Edit);return;}
            bool stale=map.stale;
            history.Add(()=>{
                (old,map.objects[i])=(map.objects[i],old);
                (stale,map.stale)=(map.stale,stale);
            });
            if(old.Landmark && map.automaticChart && (old.kind==Kind.Exit?
                old.x!=map.objects[i].x || old.z!=map.objects[i].z:old.intangible==map.objects[i].intangible))map.stale=true;
            Markers(); world.RefreshLake(); Change(); Show(Page.Edit);
        }
        void Inspector()
        {
            if(brush.tool!=Tool.Select)
            {
                Hint("Щёлкните по местности для размещения. Затем перетащите объект или задайте параметры.");
                return;
            }
            if(map.objects.Count==0) { Hint("Выберите инструмент размещения и щёлкните по земле."); return; }
            void Cycle(int step)
            {
                selected=(selected+step+map.objects.Count)%map.objects.Count;
                Markers(); Focus(); Show(Page.Edit);
            }
            Button("‹",1146,152,42,42,()=>Cycle(-1));
            Button("›",1370,152,42,42,()=>Cycle(1));
            if(!Selected) { Hint("Выберите объект в окне или стрелками вверху."); return; }
            var o=map.objects[selected];
            var old=o;
            bool media=o.kind==Kind.Model || o.kind==Kind.Speaker;
            string title=media?AssetName(o.kind==Kind.Model,o.asset):Names[(int)Tool.Start+(int)o.kind];
            TextAt(title+"  "+(selected+1),1190,152,178,42,17,Accent,true,true);
            void UpdateObject() { map.objects[selected]=o; Markers(); }
            void Done()=>Commit(old);
            Slider("X, м",206,o.x,0,map.width,v=>{o.x=v; UpdateObject();},false,Done);
            Slider("Z, м",256,o.z,0,map.length,v=>{o.z=v; UpdateObject();},false,Done);
            Button("Копия",1146,674,126,46,Duplicate);
            Button("Удалить",1280,674,132,46,Remove,Red);
            if(media){ItemInspector(selected,o);return;}
            Slider("Поворот, °",306,o.yaw,0,360,v=>{o.yaw=v; UpdateObject();},true,Done);
            if(o.kind!=Kind.Start)
            {
                Slider("Низ от земли, м",356,o.offset,Math.Min(-40,o.offset),40,v=>{o.offset=v; UpdateObject();},false,Done);
                Slider("Ширина, м",406,o.size.x,1,Math.Max(map.width,o.size.x),v=>{o.size.x=v; UpdateObject();},false,Done);
                Slider("Длина, м",456,o.size.z,1,Math.Max(map.length,o.size.z),v=>{o.size.z=v; UpdateObject();},false,Done);
                Slider("Высота, м",506,o.size.y,1,200,v=>{o.size.y=v; UpdateObject();},false,Done);
                if(o.kind==Kind.Signal)
                {
                    Slider("Связь",556,o.bars,0,5,v=>{o.bars=(int)v; UpdateObject();},true,Done);
                    Slider("Приоритет",606,o.priority,-100,100,v=>{o.priority=(int)v; UpdateObject();},true,Done);
                }
            }
            else TextAt(map.Safe(o)?"Старт доступен":"Старт заблокирован",1146,370,266,48,18,Accent);
            Hint("Тяните за центр или концы осей. Жёлтая стрелка поворачивает, белый угол меняет размер.");
        }
    }
}
