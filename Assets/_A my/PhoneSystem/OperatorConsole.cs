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
        const int Layer = 30;
        Camera desktop;
        RectTransform root;
        PhoneController phone;
        ForestOutput output;
        AudioRelay relay;
        readonly List<(Image box,Action click,Color normal)> buttons=new();
        readonly string[] selected=new string[4];
        readonly Text[] values=new Text[4];
        readonly RectTransform[] levels=new RectTransform[2];
        readonly Text[] volumes=new Text[2];
        readonly float[] gain={.8f,.8f};
        string[] inputs,outputs;
        bool menu,loading;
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
            desktop.stereoTargetEye=StereoTargetEyeMask.None;
            desktop.GetUniversalAdditionalCameraData().allowXRRendering=false;
            desktop.depth=100;
            desktop.clearFlags=CameraClearFlags.SolidColor;
            desktop.backgroundColor=Hex("09191F");
            desktop.cullingMask=1<<Layer;
            desktop.allowHDR=false;
            desktop.orthographic=true;
            var canvas=new GameObject("Рабочее место",typeof(Canvas),typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.gameObject.layer=Layer;
            root=(RectTransform)canvas.transform;
            root.SetParent(transform,false);
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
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
            if(menu) BuildMenu();
            else
            {
                phone=Instantiate(handset);
                var fingers=head.transform.parent.GetComponentsInChildren<Transform>(true)
                    .Where(t=>t.name=="Bone.006_end" && t.parent.name=="Index3").ToArray();
                if(fingers.Length!=2) Debug.LogWarning("Количество кончиков пальцев: "+fingers.Length);
                phone.Setup(head.transform,fingers);
                BuildMap();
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
            if(phone) phone.Changed-=ShowCall;
            CloseAudio();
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
            if(!root || loading) return;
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
                b.box.color=over?Color.Lerp(b.normal,Color.white,.14f):b.normal;
                if(over && Mouse.current.leftButton.wasPressedThisFrame) { b.click(); break; }
            }
        }
        Text Button(Transform parent,string label,float x,float y,float w,float h,Action click,
            string color="24404A",int size=20)
        {
            var b=Box(parent,color,x,y,w,h);
            buttons.Add((b,click,b.color));
            return Label(b.transform,label,0,0,w-6,h,size,"FFFFFF",true);
        }
        void BuildMenu()
        {
            Label(root,"ПОИСКОВО-СПАСАТЕЛЬНЫЕ РАБОТЫ     /     ТРЕНАЖЁР",0,384,1100,36,17,"74D7BA",true);
            Label(root,"Проверка связи",0,319,1200,80,54,"FFFFFF",true);
            for(int i=0;i<2;i++)
            {
                int role=i;
                var panel=Box(root,"122932",i==0?-319:319,28,614,464).transform;
                Label(panel,i==0?"01    Спасатель  /  ПК":"02    Потерявшийся  /  VR",0,183,536,50,27,"ECF6F5",true,TextAnchor.MiddleLeft);
                for(int j=0;j<2;j++)
                {
                    int k=2*i+j;
                    int y=80-138*j;
                    Label(panel,j==0?"МИКРОФОН":"НАУШНИКИ",0,y+48,536,28,15,"8EACB5",true,TextAnchor.MiddleLeft);
                    Button(panel,"‹",-242,y,52,54,()=>Cycle(k,-1),"24434E",33);
                    Button(panel,"›",242,y,52,54,()=>Cycle(k,1),"24434E",33);
                    values[k]=Label(panel,"",0,y,420,65,19);
                }
                Box(panel,"25424D",0,35,534,7);
                levels[i]=Box(panel,"6EE5C0",0,35,534,7).rectTransform;
                levels[i].pivot=new Vector2(0,.5f);
                levels[i].anchoredPosition=new Vector2(-267,35);
                Button(panel,"Проверить звук",-147,-159,239,54,()=>Test(role));
                Button(panel,"−",34,-159,54,54,()=>Volume(role,-.05f));
                volumes[i]=Label(panel,"",138,-159,145,54,21);
                Button(panel,"+",240,-159,54,54,()=>Volume(role,.05f));
            }
            status=Label(root,"",0,-243,1300,44,21,"FFD38C");
            monitorLabel=Button(root,"Проверить микрофоны",-458,-320,336,72,Monitor);
            Button(root,"Сохранить",-156,-320,220,72,Save);
            Button(root,"Тест связи",110,-320,264,72,()=>StartSession("TestMap"));
            Button(root,"Начать",446,-320,360,72,()=>StartSession("SampleScene"),"10765F",26);
            Label(root,"PICO 4     /     PICO Connect     •     SteamVR",0,-401,1000,30,17,"8EACB5");
            UpdateMenu();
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
