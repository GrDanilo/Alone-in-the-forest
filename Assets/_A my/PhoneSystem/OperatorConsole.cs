using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Forest.Phone.PanelUI;

namespace Forest.Phone
{
    public sealed partial class OperatorConsole : MonoBehaviour
    {
        public PhoneController handset;
        public SignalQuality quality;
        public Texture2D map;
        internal int? initialCharge;
        internal int initialMinute=-1;
        const int Layer = 30;
        Camera desktop;
        RectTransform root;
        PhoneController phone;
        ForestOutput output;
        DeskAudio effects;
        AudioRelay relay;
        readonly List<(Image box,Action click,Face normal)> buttons=new();
        readonly string[] selected=new string[4];
        readonly Text[] values=new Text[4];
        readonly RectTransform[] levels=new RectTransform[2];
        readonly Text[] volumes=new Text[2];
        readonly float[] gain={.8f,.8f};
        string[] inputs,outputs;
        bool menu,loading;
        Maps.MapDesk desk;
        Text status,monitorLabel;
        float nextPoll;
        static readonly string[] fields={"Микрофон ПК","Наушники ПК","Микрофон VR","Наушники VR"};
        string[] Options(int i) => (i%2==0)?inputs:outputs;

        void Start()
        {
            menu=gameObject.scene.name=="Menu";
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            var head=Camera.main;
            if(!head) { Debug.LogError("Не найдена активная VR-камера"); return; }
            head.cullingMask &= ~(1<<Layer);
            output=head.gameObject.AddComponent<ForestOutput>();
            desktop=new GameObject("Экран спасателя",typeof(Camera)).GetComponent<Camera>();
            desktop.transform.SetParent(transform,false);
            desktop.GetUniversalAdditionalCameraData().allowXRRendering=false;
            desktop.depth=100;
            desktop.clearFlags=CameraClearFlags.SolidColor;
            desktop.backgroundColor=Hex("4B72B8");
            desktop.cullingMask=1<<Layer;
            desktop.allowHDR=false;
            desktop.orthographic=true;
            var canvas=new GameObject("Рабочее место",typeof(Canvas),typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.gameObject.layer=Layer;
            root=(RectTransform)canvas.transform;
            root.SetParent(transform,false);
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.pixelPerfect=true;
            canvas.worldCamera=desktop;
            canvas.planeDistance=1;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1440,900);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            ReadDevices();
            for(int i=0;i<4;i++)
            {
                string[] options=Options(i);
                bool vr=i>=2;
                var fallback=options.FirstOrDefault(x=>x.ToLowerInvariant().Contains("pico")==vr &&
                    (!vr || x!=selected[i-2])) ?? options.ElementAtOrDefault(vr?1:0) ?? "";
                selected[i]=PlayerPrefs.GetString("Forest.Device."+i,fallback);
            }
            for(int i=0;i<2;i++) gain[i]=PlayerPrefs.GetFloat("Forest.Volume."+i,.8f);
            effects=new DeskAudio(Maps.SceneryCatalog.Load());
            RouteEffects();
            if(menu)
            {
                BuildMenu();
                if(Maps.Training.resume!=null) OpenDesk(true);
            }
            else
            {
                phone=Instantiate(handset);
                if(initialCharge.HasValue) phone.GetComponent<PhoneBattery>().SetInitialCharge(initialCharge.Value);
                var fingers=head.transform.parent.GetComponentsInChildren<Transform>(true)
                    .Where(t=>t.name=="Bone.006_end" && t.parent.name=="Index3").ToArray();
                if(fingers.Length!=2) Debug.LogWarning("Количество кончиков пальцев: "+fingers.Length);
                phone.Setup(head.transform,fingers,initialMinute);
                BuildMap();
                BuildCheats(head);
                phone.Changed+=ShowCall;
                Connect();
            }
        }
        void ReadDevices()
        {
            inputs=WavePort.Names(true);
            outputs=WavePort.Names(false);
        }
        void CloseAudio()
        {
            if(output) output.relay=null;
            if(phone) { phone.End(); phone.audioLink=null; }
            relay?.Dispose();
            relay=null;
            if(monitorLabel) monitorLabel.text="Проверить микрофоны";
        }
        void OnDisable()
        {
            ReleaseCheats();
            effects?.Dispose();
            if(phone) phone.Changed-=ShowCall;
            CloseAudio();
        }
        void RouteEffects()
        {
            effects.device=Array.IndexOf(outputs,selected[1]);
            effects.volume=gain[0];
        }
        string Problem()
        {
            for(int i=0;i<4;i++) if(!Options(i).Contains(selected[i])) return fields[i]+" • устройство недоступно";
            if(selected[0]==selected[2]) return "Выберите разные микрофоны для двух участников";
            if(selected[1]==selected[3]) return "Выберите разные наушники для двух участников";
            return "";
        }
        bool Connect()
        {
            var issue=Problem();
            if(issue!="") { status.text=issue+(menu?"":"  •  F2 — настройки"); return false; }
            if(relay==null)
            {
                int[] ids=new int[4];
                for(int i=0;i<4;i++) ids[i]=Array.IndexOf(Options(i),selected[i]);
                relay=new AudioRelay(ids,quality,gain[0],gain[1]);
                output.relay=relay;
                if(phone) phone.audioLink=relay;
            }
            status.text="";
            return true;
        }
        void Save()
        {
            for(int i=0;i<4;i++) PlayerPrefs.SetString("Forest.Device."+i,selected[i]);
            for(int i=0;i<2;i++) PlayerPrefs.SetFloat("Forest.Volume."+i,gain[i]);
            PlayerPrefs.Save();
            status.text=Problem()==""?"Настройки сохранены":Problem();
        }
        void RefreshDevices()
        {
            var oldInputs=inputs;
            var oldOutputs=outputs;
            ReadDevices();
            RouteEffects();
            if(oldInputs.SequenceEqual(inputs) && oldOutputs.SequenceEqual(outputs)) return;
            CloseAudio();
            if(menu) UpdateMenu(); else Connect();
        }
        Vector2 Pointer()
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root,Mouse.current.position.ReadValue(),desktop,out var pt);
            return pt;
        }
        void Update()
        {
            if(!root || loading || desk) return;
            if(Time.unscaledTime>=nextPoll)
            {
                nextPoll=Time.unscaledTime+2;
                RefreshDevices();
            }
            if(relay?.error!=null)
            {
                status.text=relay.error+(menu?" • проверьте устройства":" • F2 — настройки");
                CloseAudio();
            }
            if(menu)
            {
                levels[0].localScale=new Vector3(Mathf.Clamp01((relay?.pcLevel??0)*3),1,1);
                levels[1].localScale=new Vector3(Mathf.Clamp01((relay?.vrLevel??0)*3),1,1);
            }
            else MapUpdate();
            if(Mouse.current==null) return;
            foreach(var b in buttons)
            {
                if(!b.box.gameObject.activeInHierarchy) continue;
                bool over=RectTransformUtility.RectangleContainsScreenPoint(b.box.rectTransform,Mouse.current.position.ReadValue(),desktop);
                if(over && OverCheats() && !b.box.transform.IsChildOf(cheats))over=false;
                Luna.Hover(b.box,b.normal,over,Mouse.current.leftButton.isPressed);
                if(over) effects.Point(b.box,Mouse.current.leftButton.wasPressedThisFrame,b.normal==Face.Go);
                if(over && Mouse.current.leftButton.wasPressedThisFrame) { b.click(); break; }
            }
        }
        Text Button(Transform parent,string label,float x,float y,float w,float h,Action click,
            Face color=Face.Button,int size=20)
        {
            var b=Box(parent,color,x,y,w,h);
            buttons.Add((b,click,color));
            bool accent=color==Face.Go || color==Face.Stop;
            var text=Label(b.transform,label,0,0,w-6,h,size,accent?Luna.Paper:Luna.Ink,true);
            if(color==Face.Go && w>=300) Luna.Symbol(b.transform,Emblem.Play,94,0,38);
            if(accent) ShadowText(text);
            return text;
        }
        void BuildMenu()
        {
            Luna.Desktop(root);
            Box(root,Face.Frame,0,0,1320,878);
            Box(root,Face.Caption,0,408,1320,62);
            Luna.Symbol(root,Emblem.Landscape,-620,408,43);
            ShadowText(Label(root,"Тренажёр поисково-спасательных работ",28,408,1220,54,24,Luna.Paper,true,TextAnchor.MiddleLeft));
            Luna.Symbol(root,Emblem.Sound,-593,316,64);
            Label(root,"Проверка связи",40,316,1170,80,40,Luna.Blue,true,TextAnchor.MiddleLeft);
            for(int i=0;i<2;i++)
            {
                int role=i;
                var panel=Box(root,Face.Field,i==0?-319:319,28,614,464).transform;
                Box(panel,Face.Group,0,190,610,80);
                Luna.Symbol(panel,i==0?Emblem.Computer:Emblem.Visor,-251,190,54);
                Label(panel,i==0?"01    Спасатель  /  ПК":"02    Потерявшийся  /  VR",38,190,492,50,25,Luna.Blue,true,TextAnchor.MiddleLeft);
                for(int j=0;j<2;j++)
                {
                    int k=2*i+j;
                    int y=80-138*j;
                    Label(panel,j==0?"МИКРОФОН":"НАУШНИКИ",0,y+48,536,28,15,Luna.Muted,true,TextAnchor.MiddleLeft);
                    Button(panel,"‹",-242,y,52,54,()=>Cycle(k,-1),Face.Button,33);
                    Button(panel,"›",242,y,52,54,()=>Cycle(k,1),Face.Button,33);
                    Box(panel,Face.Field,0,y,416,54);
                    values[k]=Label(panel,"",0,y,400,52,18,Luna.Ink,true);
                    values[k].resizeTextForBestFit=true;
                    values[k].resizeTextMinSize=12;
                    values[k].resizeTextMaxSize=18;
                }
                Box(panel,Face.Rail,0,35,534,7);
                levels[i]=Box(panel,Face.Fill,0,35,534,7).rectTransform;
                levels[i].pivot=new Vector2(0,.5f);
                levels[i].anchoredPosition=new Vector2(-267,35);
                Button(panel,"Проверить звук",-147,-159,239,54,()=>Test(role));
                Button(panel,"−",34,-159,54,54,()=>Volume(role,-.05f));
                volumes[i]=Label(panel,"",138,-159,145,54,21);
                Button(panel,"+",240,-159,54,54,()=>Volume(role,.05f));
            }
            status=Label(root,"",0,-243,1300,44,21,Luna.Warning);
            monitorLabel=Button(root,"Проверить микрофоны",-458,-320,336,72,Monitor);
            Button(root,"Сохранить",-156,-320,220,72,Save);
            Button(root,"Тест связи",110,-320,264,72,()=>StartSession("TestMap"));
            Button(root,"Начать",446,-320,360,72,()=>OpenDesk(false),Face.Go,26);
            Button(root,"Редактор карт",446,-401,360,56,()=>OpenDesk(true));
            Label(root,"PICO 4     /     PICO Connect     •     SteamVR",-190,-401,800,30,17,Luna.Muted);
            UpdateMenu();
        }
        void OpenDesk(bool edit)
        {
            CloseAudio();
            foreach(Transform child in root) child.gameObject.SetActive(false);
            desk=gameObject.AddComponent<Maps.MapDesk>();
            desk.effects=effects;
            desk.Open(root,desktop,map,edit,()=>{
                foreach(Transform child in root) child.gameObject.SetActive(true);
                UpdateMenu();
            },()=>{ if(Problem()=="") Save(); loading=true; });
        }
        void StartSession(string scene)
        {
            if(Problem()=="") Save();
            CloseAudio();
            loading=true;
            status.text="Загрузка местности…";
            SceneManager.LoadSceneAsync(scene);
        }
        void Cycle(int index,int direction)
        {
            CloseAudio();
            var options=Options(index);
            if(options.Length>0)
            {
                int old=Array.IndexOf(options,selected[index]);
                selected[index]=options[old<0?0:(old+direction+options.Length)%options.Length];
            }
            UpdateMenu();
        }
        void UpdateMenu()
        {
            RouteEffects();
            for(int i=0;i<4;i++) values[i].text=selected[i]==""?"Нет устройства":selected[i].Length>=31?selected[i]+"…":selected[i];
            for(int i=0;i<2;i++) volumes[i].text=Mathf.RoundToInt(gain[i]*100)+" %";
            status.text=Problem();
        }
        void Volume(int i,float step)
        {
            gain[i]=Mathf.Clamp01(gain[i]+step);
            if(relay!=null) { relay.pcVolume=gain[0]; relay.vrVolume=gain[1]; }
            UpdateMenu();
        }
        void Test(int i)
        {
            if(!Connect()) return;
            if(i==0) relay.pcSound=Sound.Test; else relay.vrSound=Sound.Test;
            CancelInvoke(nameof(Silence));
            Invoke(nameof(Silence),.55f);
        }
        void Silence()
        {
            if(relay!=null) relay.pcSound=relay.vrSound=Sound.Silent;
        }
        void Monitor()
        {
            if(!Connect()) return;
            relay.monitor=!relay.monitor;
            monitorLabel.text=relay.monitor?"Остановить проверку":"Проверить микрофоны";
        }
    }
}
