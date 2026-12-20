using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using Unity.XR.CoreUtils;
using static Forest.Phone.PanelUI;

namespace Forest.Phone
{
    public sealed partial class OperatorConsole
    {
        enum View { Map, Flight, FirstPerson }
        View mode;
        Camera eyes,observer;
        RawImage feed;
        RenderTexture frame;
        RectTransform cheats,mapTools,playerMark;
        Texture2D markerIcon;
        Text viewTitle,viewHelp,speedLabel,phoneAction;
        Text mapView,flightView,headView,markerAction,sunAction;
        Terrain terrain;
        Maps.MapWorld world;
        Light sun;
        Quaternion oldRotation;
        Color oldColor;
        float oldIntensity;
        bool oldFog,bright,mark,looking;
        Vector2 angles;
        ContinuousMoveProvider movement;
        float baseSpeed;
        static readonly float[] Speeds={.25f,.5f,.75f,1,1.25f,1.5f,1.75f,2,2.5f,3,4,5,6,8,10};
        const int NormalSpeed=3;
        int speedIndex=NormalSpeed;

        void BuildCheats(Camera head)
        {
            eyes=head;
            var origin=head.GetComponentInParent<XROrigin>();
            if(origin)movement=origin.GetComponentInChildren<ContinuousMoveProvider>();
            if(movement)baseSpeed=movement.moveSpeed;
            terrain=Terrain.activeTerrain;
            if(terrain)world=terrain.GetComponentInParent<Maps.MapWorld>();
            sun=RenderSettings.sun;
            if(!sun)foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if(light.type==LightType.Directional && light.gameObject.scene==gameObject.scene)
                {sun=light;break;}

            viewHelp=Label(header,"",248,0,410,64,16,Luna.Paper,true);
            var screen=Rect(root,"Наблюдение",0,0,0,0);
            screen.anchorMin=Vector2.zero;
            screen.anchorMax=Vector2.one;
            screen.SetAsFirstSibling();
            feed=screen.gameObject.AddComponent<RawImage>();
            feed.raycastTarget=false;
            screen.gameObject.SetActive(false);

            cheats=Box(root,Face.Frame,-217,-424,398,644).rectTransform;
            cheats.name="Чит-меню";
            cheats.anchorMin=cheats.anchorMax=Vector2.one;
            Box(cheats,Face.Caption,0,293,398,58);
            Luna.Symbol(cheats,Emblem.Computer,-161,294,37);
            ShadowText(Label(cheats,"Чит-меню",-8,294,248,44,23,Luna.Paper,true,TextAnchor.MiddleLeft));
            Button(cheats,"×",166,294,38,38,TogglePanel,Face.Stop,27);

            void Heading(string text,float y)
            {
                Label(cheats,text,0,y,350,28,16,Luna.Blue,true,TextAnchor.MiddleLeft);
            }
            Heading("ВИД НА ПК",228);
            mapView=Button(cheats,"Карта спасателя",0,183,350,44,()=>SwitchView(View.Map),Face.Button,18);
            flightView=Button(cheats,"Свободный полёт",0,131,350,44,()=>SwitchView(mode==View.Flight?View.Map:View.Flight),Face.Button,18);
            headView=Button(cheats,"Глазами потерявшегося",0,79,350,44,()=>SwitchView(mode==View.FirstPerson?View.Map:View.FirstPerson),Face.Button,18);
            Heading("ПОМОЩЬ В ТРЕНИРОВКЕ",24);
            void Row(string title,int y)
            {
                Label(cheats,title,-56,y,238,44,17,Luna.Ink,true,TextAnchor.MiddleLeft);
            }
            Row("Метка на карте",-17);
            markerAction=Button(cheats,"",123,-17,104,40,()=>SetMarker(!mark),Face.Button,17);
            Row("Яркое солнце в зените",-67);
            sunAction=Button(cheats,"",123,-67,104,40,()=>SetSun(!bright),Face.Button,17);
            phoneAction=Button(cheats,"Вернуть телефон",0,-122,350,44,ReturnHandset,Face.Button,18);
            Heading("СКОРОСТЬ VR-ИГРОКА",-172);
            Button(cheats,"−",-150,-215,50,44,()=>SetSpeed(speedIndex-1),Face.Button,24);
            Box(cheats,Face.Field,-60,-215,112,44);
            speedLabel=Label(cheats,"",-60,-215,110,44,21,Luna.Blue,true);
            Button(cheats,"+",30,-215,50,44,()=>SetSpeed(speedIndex+1),Face.Button,24);
            Button(cheats,"Сброс",120,-215,110,44,()=>SetSpeed(NormalSpeed),Face.Button,17);
            Button(cheats,"Выключить все читы",0,-278,350,46,ResetCheats,Face.Button,18);
            cheats.gameObject.SetActive(false);
            RefreshPanel();
        }
        void TogglePanel()
        {
            StopLooking();
            dragging=false;
            cheats.gameObject.SetActive(!cheats.gameObject.activeSelf);
            RefreshPanel();
        }
        bool OverCheats()=>cheats && cheats.gameObject.activeSelf && Mouse.current!=null &&
            RectTransformUtility.RectangleContainsScreenPoint(cheats,Mouse.current.position.ReadValue(),desktop);

        void RefreshPanel()
        {
            void Select(Text label,bool selected)
            {
                var image=label.transform.parent.GetComponent<Image>();
                var face=selected?Face.Selected:Face.Button;
                for(int i=0;i<buttons.Count;i++)
                    if(buttons[i].box==image)
                    {
                        buttons[i]=(image,buttons[i].click,face);
                        Luna.Style(image,face);
                        break;
                    }
            }
            Select(mapView,mode==View.Map);
            Select(flightView,mode==View.Flight);
            Select(headView,mode==View.FirstPerson);
            Select(markerAction,mark);
            Select(sunAction,bright);
            markerAction.text=mark?"Вкл.":"Выкл.";
            sunAction.text=bright?"Вкл.":"Выкл.";
            speedLabel.text=movement?$"×{Speeds[speedIndex]:0.##}":"—";
            phoneAction.text=phone.CanUndoReturn?"Отменить возврат телефона":"Вернуть телефон";
        }
        void ReturnHandset()
        {
            bool undo=phone.CanUndoReturn;
            phone.ToggleReturn();
            message.text=undo?"Телефон на прежнем месте":phone.InHand?"Телефон уже в руке":
                phone.CanUndoReturn?"Телефон возвращён":"Телефон уже перед игроком";
            hideAt=Time.unscaledTime+2;
            RefreshPanel();
        }
        void SetSpeed(int index)
        {
            if(!movement)return;
            speedIndex=Mathf.Clamp(index,0,Speeds.Length-1);
            movement.moveSpeed=baseSpeed*Speeds[speedIndex];
            RefreshPanel();
        }
        void SetSun(bool on)
        {
            if(!sun || on==bright)return;
            bright=on;
            if(on)
            {
                oldRotation=sun.transform.rotation;
                oldColor=sun.color;
                oldIntensity=sun.intensity;
                oldFog=RenderSettings.fog;
                RenderSettings.fog=false;
                float intensity=Mathf.Max(2.5f,oldIntensity+1);
                if(world)
                {
                    var weather=world.map.weather;
                    weather.pitch=90;
                    weather.intensity=intensity;
                    weather.color=Color.white;
                    world.SetEnvironment(weather);
                }
                else
                {
                    sun.transform.rotation=Quaternion.Euler(90,0,0);
                    sun.color=Color.white;
                    sun.intensity=intensity;
                }
            }
            else
            {
                if(world)world.UpdateLight();
                sun.transform.rotation=oldRotation;
                sun.intensity=oldIntensity;
                sun.color=oldColor;
                RenderSettings.fog=oldFog;
            }
            RefreshPanel();
        }
        void ResetCheats()
        {
            SwitchView(View.Map);
            SetMarker(false);
            SetSpeed(NormalSpeed);
            SetSun(false);
            if(phone.CanUndoReturn)phone.ToggleReturn();
            RefreshPanel();
        }

        void SetMarker(bool enabled)
        {
            mark=enabled;
            if(mark && !playerMark)
            {
                playerMark=Rect(chart,"Положение VR-игрока",0,0,34,34);
                markerIcon=new Texture2D(64,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                Color red=Hex("E52913"),edge=Hex("571206");
                for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                {
                    float r=Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f));
                    markerIcon.SetPixel(x,y,r>31?Color.clear:r>27?edge:r>20 || r<6?Color.white:red);
                }
                markerIcon.Apply(false,true);
                var dot=playerMark.gameObject.AddComponent<RawImage>();
                dot.raycastTarget=false;
                dot.texture=markerIcon;
            }
            if(playerMark)playerMark.gameObject.SetActive(mark);
            RefreshPanel();
        }
        void PositionMark()
        {
            var p=eyes.transform.position;
            if(testMap)
            {
                // In the radio test, +Z runs left to right across seven 4 m platforms.
                playerMark.anchoredPosition=new Vector2(Mathf.Clamp((p.z-12)*45,-624,624),Mathf.Clamp(-p.x*32,-96,96));
                return;
            }
            if(!terrain)return;
            var t=terrain.transform.InverseTransformPoint(p);
            var size=terrain.terrainData.size;
            Vector2 uv=new(t.x/size.x,t.z/size.z);
            if(!world)
            {
                // SampleScene's illustrated chart faces -X. Its printed pickup and house
                // are slightly displaced relative to the orthographic terrain projection.
                uv=new Vector2(uv.y,1-uv.x);
                float Weight(float u,float v)=>Mathf.SmoothStep(1,0,Vector2.Distance(uv,new Vector2(u,v))/.25f);
                uv+=new Vector2(.045f,-.006f)*Weight(.84f,.724f)+new Vector2(.017f,.025f)*Weight(.55f,.594f);
            }
            playerMark.anchorMin=playerMark.anchorMax=new Vector2(Mathf.Clamp01(uv.x),Mathf.Clamp01(uv.y));
        }

        void SwitchView(View next)
        {
            StopLooking();
            dragging=false;
            mode=next;
            bool plan=next==View.Map;
            chart.gameObject.SetActive(plan);
            if(mapTools)mapTools.gameObject.SetActive(plan);
            viewTitle.text=plan?(testMap?"Тест связи":"Карта местности"):
                next==View.Flight?"Свободный полёт":"Глазами игрока";
            viewHelp.text=plan?"":next==View.Flight?
                "WASD — полёт    •    ПКМ — обзор\nQ / E — высота    •    Shift — быстрее":"Камера VR-игрока";
            feed.gameObject.SetActive(!plan);
            if(plan)StopCamera();
            else
            {
                if(!observer)
                {
                    observer=new GameObject("Камера наблюдения ПК").AddComponent<Camera>();
                    observer.transform.SetParent(transform,false);
                    observer.GetUniversalAdditionalCameraData().allowXRRendering=false;
                    observer.stereoTargetEye=StereoTargetEyeMask.None;
                    observer.cullingMask=eyes.cullingMask & ~(1<<Layer);
                    observer.clearFlags=eyes.clearFlags;
                    observer.backgroundColor=eyes.backgroundColor;
                    observer.farClipPlane=eyes.farClipPlane;
                    observer.allowHDR=false;
                    observer.depth=desktop.depth-1;
                }
                observer.nearClipPlane=next==View.Flight?.05f:eyes.nearClipPlane;
                observer.fieldOfView=next==View.Flight?65:Mathf.Clamp(eyes.fieldOfView,55,110);
                observer.transform.SetPositionAndRotation(eyes.transform.position,eyes.transform.rotation);
                if(next==View.Flight)
                {
                    var a=eyes.transform.eulerAngles;
                    angles=new Vector2(Mathf.Clamp(Mathf.DeltaAngle(0,a.x),-89,89),a.y);
                    observer.transform.rotation=Quaternion.Euler(angles.x,angles.y,0);
                }
                FitFrame();
            }
            RefreshPanel();
        }
        void FitFrame()
        {
            // Keep a single monoscopic view, at most 1080p, only while observing.
            int w=Mathf.Max(1,desktop.pixelWidth),h=Mathf.Max(1,desktop.pixelHeight);
            float scale=Mathf.Min(1,Mathf.Min(1920f/w,1080f/h));
            w=Mathf.Max(1,Mathf.RoundToInt(w*scale));
            h=Mathf.Max(1,Mathf.RoundToInt(h*scale));
            if(frame && frame.width==w && frame.height==h)return;
            ReleaseFrame();
            frame=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){name="Вид спасателя"};
            observer.targetTexture=frame;
            observer.aspect=(float)w/h;
            feed.texture=frame;
        }
        void ReleaseFrame()
        {
            if(!frame)return;
            if(observer)observer.targetTexture=null;
            if(feed)feed.texture=null;
            frame.Release();
            Destroy(frame);
            frame=null;
        }
        void StopCamera()
        {
            ReleaseFrame();
            if(observer)
            {
                observer.enabled=false;
                Destroy(observer.gameObject);
                observer=null;
            }
        }
        void StopLooking()
        {
            if(!looking)return;
            looking=false;
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
        }
        void OnApplicationFocus(bool focused)
        {
            if(!focused)StopLooking();
        }
        void Flight()
        {
            var mouse=Mouse.current;
            if(phone.State==CallState.Ringing) { StopLooking();return; }
            if(mouse==null || !mouse.rightButton.isPressed)StopLooking();
            else if(mouse.rightButton.wasPressedThisFrame && !OverCheats())
            {
                looking=true;
                Cursor.lockState=CursorLockMode.Locked;
                Cursor.visible=false;
            }
            var t=observer.transform;
            if(looking)
            {
                Vector2 delta=mouse.delta.ReadValue();
                angles.x=Mathf.Clamp(angles.x-delta.y*.15f,-89,89);
                angles.y+=delta.x*.15f;
                t.rotation=Quaternion.Euler(angles.x,angles.y,0);
            }
            var k=Keyboard.current;
            if(k==null)return;
            Vector3 direction=t.forward*(k.wKey.ReadValue()-k.sKey.ReadValue())+
                t.right*(k.dKey.ReadValue()-k.aKey.ReadValue())+Vector3.up*(k.eKey.ReadValue()-k.qKey.ReadValue());
            t.position+=Vector3.ClampMagnitude(direction,1)*(k.shiftKey.isPressed?32:6)*Time.unscaledDeltaTime;
        }
        void UpdateCheats()
        {
            if(cheats.gameObject.activeSelf)
            {
                cheats.anchoredPosition=new Vector2(-217,full?-340:-424);
                if(!phone.CanUndoReturn && phoneAction.text!="Вернуть телефон")RefreshPanel();
            }
            if(mode==View.Flight)Flight();
            if(observer)FitFrame();
        }
        void LateUpdate()
        {
            if(!eyes || loading)return;
            if(mode==View.FirstPerson && observer)
                observer.transform.SetPositionAndRotation(eyes.transform.position,eyes.transform.rotation);
            if(mark && mode==View.Map)PositionMark();
        }
        void ReleaseCheats()
        {
            StopLooking();
            StopCamera();
            if(markerIcon)Destroy(markerIcon);
            if(movement)movement.moveSpeed=baseSpeed;
            if(bright && sun && cheats && gameObject.scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                SetSun(false);
        }
    }
}
