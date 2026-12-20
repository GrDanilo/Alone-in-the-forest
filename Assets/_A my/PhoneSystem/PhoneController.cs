using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using static Forest.Phone.PanelUI;

namespace Forest.Phone
{
    public enum CallState { Idle, Ringing, Connected }
    [RequireComponent(typeof(PhoneBattery),typeof(PhoneSignalReceiver),typeof(XRGrabInteractable))]
    public sealed class PhoneController : MonoBehaviour
    {
        [Tooltip("Смещение рта от центра VR-камеры, м")] public Vector3 mouthOffset = new(0,-.09f,.055f);
        [Tooltip("Чувствительность микрофона по расстоянию")] public AnimationCurve microphone = Curve();
        [Tooltip("Слышимость динамика по расстоянию")] public AnimationCurve speaker = Curve();
        public Light flashlight;
        static AnimationCurve Curve() => new(new(0,1),new(.15f,1),new(.3f,.8f),new(.5f,.55f),
            new(1,.25f),new(2,.08f),new(3,.02f),new(4,0));
        public CallState State { get; private set; }
        public event Action Changed;
        public string Duration { get; private set; } = "00:00";
        internal AudioRelay audioLink;
        Transform head;
        Transform[] tips;
        bool[] pressed;
        PhoneBattery battery;
        PhoneSignalReceiver signal;
        Rigidbody body;
        XRGrabInteractable grab;
        Canvas display;
        Text power,clock,title,subtitle,action,torch,warning;
        Image callButton,lightButton;
        readonly Image[] bars=new Image[5];
        double started,last,noticeUntil,warnUntil;
        double clockStarted;
        int initialMinute,shownMinute=-1;
        string notice;
        int previousPower=-1,previousBars=-1,previousSecond=-1;
        bool docked;
        Pose previousPlace;
        internal bool CanUndoReturn { get; private set; }
        internal bool InHand=>grab.isSelected;
        public void Setup(Transform cameraHead,Transform[] fingers,int startMinute=-1)
        {
            head=cameraHead;
            tips=fingers;
            pressed=new bool[tips.Length];
            body=GetComponent<Rigidbody>();
            grab=GetComponent<XRGrabInteractable>();
            battery=GetComponent<PhoneBattery>();
            signal=GetComponent<PhoneSignalReceiver>();
            grab.selectEntered.AddListener(_=>{docked=false; CanUndoReturn=false;});
            grab.selectExited.AddListener(_=>{
                if(!grab.isSelected) { body.isKinematic=false; body.useGravity=true; body.WakeUp(); }
            });
            CreateDisplay();
            initialMinute=startMinute;
            clockStarted=last=Time.realtimeSinceStartupAsDouble;
            UpdateClock(last);
            ReturnPhone();
            Refresh();
        }
        void UpdateClock(double now)
        {
            // Count whole minutes from this training, independent of calls and Time.timeScale.
            int minute=initialMinute<0 ? (int)DateTime.Now.TimeOfDay.TotalMinutes
                : (initialMinute+(int)((now-clockStarted)/60))%(24*60);
            if(minute==shownMinute)return;
            shownMinute=minute;
            clock.text=$"{minute/60:00}:{minute%60:00}";
        }
        public void ReturnPhone()
        {
            if(grab.isSelected) return;
            body.isKinematic=true;
            body.useGravity=false;
            docked=true;
            Dock();
        }
        internal void ToggleReturn()
        {
            if(grab.isSelected)return;
            if(CanUndoReturn)
            {
                CanUndoReturn=docked=false;
                body.isKinematic=false;
                body.useGravity=true;
                body.position=previousPlace.position;
                body.rotation=previousPlace.rotation;
                transform.SetPositionAndRotation(previousPlace.position,previousPlace.rotation);
                body.linearVelocity=Vector3.zero;
                body.angularVelocity=Vector3.zero;
                body.WakeUp();
                return;
            }
            if(docked)return;
            previousPlace=new Pose(body.position,body.rotation);
            CanUndoReturn=true;
            ReturnPhone();
        }
        void Dock()
        {
            var flat=Quaternion.Euler(0,head.eulerAngles.y,0);
            transform.SetPositionAndRotation(head.position+flat*new Vector3(.14f,-.29f,.38f),
                flat*Quaternion.Euler(32,0,0));
        }
        void CreateDisplay()
        {
            display=new GameObject("Экран",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            display.renderMode=RenderMode.WorldSpace;
            var r=(RectTransform)display.transform;
            r.SetParent(transform,false);
            r.localPosition=new Vector3(0,0,-.0048f);
            r.localScale=Vector3.one*.0001f;
            r.sizeDelta=new Vector2(656,1340);
            Box(r,Face.Frame,0,0,656,1340);
            Box(r,Face.Caption,0,599,656,142);
            Box(r,Face.Group,0,390,626,124);
            Box(r,Face.Field,0,160,626,292);
            for(int i=0;i<5;i++) bars[i]=Box(r,"FFFFFF",-268+19*i,580+i*5,13,16+i*10);
            clock=Label(r,"",0,600,210,70,43,Luna.Paper);
            power=Label(r,"",205,600,200,70,44);
            Label(r,"ЭКСТРЕННЫЙ ВЫЗОВ",0,390,630,65,41,Luna.Blue,true);
            title=Label(r,"",0,244,640,105,66,Luna.Blue,true);
            subtitle=Label(r,"",0,125,640,92,47);
            warning=Label(r,"",0,35,630,65,40,Luna.Warning);
            callButton=Box(r,Face.Go,0,-171,540,184);
            action=Label(callButton.transform,"",0,0,535,140,61,"FFFFFF",true);
            lightButton=Box(r,Face.Button,0,-444,540,156);
            torch=Label(lightButton.transform,"",0,0,530,130,48);
        }
        void Refresh()
        {
            display.enabled=battery.Charge>0;
            title.text=State==CallState.Idle?"Помощь":"Спасатель";
            subtitle.text=State switch {CallState.Ringing=>"Вызов…", CallState.Connected=>Duration,
                _=>notice??(signal.Strength==0?"Нет сети":"Готов к вызову")};
            action.text=State==CallState.Idle?"Позвонить":"Завершить";
            Luna.Style(callButton,State!=CallState.Idle?Face.Stop:signal.Strength==0?Face.Down:Face.Go);
            action.color=Hex(State==CallState.Idle && signal.Strength==0?Luna.Muted:Luna.Paper);
            torch.text=flashlight.enabled?"Фонарик   ВКЛ":"Фонарик   ВЫКЛ";
            Luna.Style(lightButton,flashlight.enabled?Face.Selected:Face.Button);
            Changed?.Invoke();
        }
        void Notify(string message)
        {
            notice=message;
            noticeUntil=Time.unscaledTimeAsDouble+3;
            Refresh();
        }
        public void Accept()
        {
            if(State!=CallState.Ringing || signal.Strength==0 || battery.Charge<=0) return;
            if(audioLink==null || audioLink.error!=null) { End("Нет соединения"); return; }
            State=CallState.Connected;
            started=Time.unscaledTimeAsDouble;
            previousSecond=-1;
            Duration="00:00";
            audioLink.vrSound=audioLink.pcSound=Sound.Silent;
            audioLink.talk=true;
            Refresh();
        }
        public void End(string reason="Вызов завершён")
        {
            if(State==CallState.Idle) return;
            if(audioLink!=null)
            {
                audioLink.talk=false;
                audioLink.pcSound=Sound.End;
                audioLink.vrSound=signal.Strength==0?Sound.Lost:Sound.End;
            }
            State=CallState.Idle;
            Notify(reason);
        }
        void PressCall()
        {
            if(State!=CallState.Idle) { End(); return; }
            if(signal.Strength==0) { Notify("Нет сети"); return; }
            if(audioLink==null || audioLink.error!=null) { Notify("Нет соединения"); return; }
            State=CallState.Ringing;
            audioLink.pcSound=Sound.Ring;
            audioLink.vrSound=Sound.Calling;
            Refresh();
        }
        void Touch()
        {
            for(int i=0;i<tips.Length;i++)
            {
                var tip=tips[i];
                if(!tip || !tip.gameObject.activeInHierarchy) continue;
                var holder=grab.firstInteractorSelecting?.transform;
                if(holder && tip.IsChildOf(holder.parent)) continue;
                Vector3 p=display.transform.InverseTransformPoint(tip.position);
                if(p.z < -145 || Mathf.Abs(p.x)>345 || Mathf.Abs(p.y)>680) pressed[i]=false;
                if(pressed[i] || p.z < -65 || p.z>40 || Mathf.Abs(p.x)>275) continue;
                pressed[i]=true;
                if(Mathf.Abs(p.y+171)<96) PressCall();
                else if(Mathf.Abs(p.y+444)<84) { flashlight.enabled=!flashlight.enabled; Refresh(); }
            }
        }
        void LateUpdate()
        {
            if(!head) return;
            if(docked) Dock();
            double now=Time.realtimeSinceStartupAsDouble;
            double before=battery.Charge;
            battery.Drain(now-last,State==CallState.Connected,flashlight.enabled);
            last=now;
            if(battery.Charge<=0)
            {
                flashlight.enabled=false;
                End();
                display.enabled=false;
                return;
            }
            int percent=(int)Math.Ceiling(battery.Charge);
            if(previousPower!=percent)
            {
                power.text=percent+"%";
                previousPower=percent;
                power.color=Hex(percent<=20?"FFE65B":"FFFFFF");
                if((before>20 && percent<=20)||(before>10 && percent<=10)||(before>5 && percent<=5))
                {
                    warning.text="Низкий заряд • "+percent+"%";
                    warnUntil=now+5;
                }
            }
            if(now>warnUntil && warning.text.Length>0) warning.text="";
            if(signal.Strength!=previousBars)
            {
                previousBars=signal.Strength;
                for(int i=0;i<5;i++) bars[i].color=Hex(i<previousBars?"FFFFFF":"17387A");
                if(previousBars==0) End("Связь потеряна");
                Refresh();
            }
            if(audioLink!=null)
            {
                if(audioLink.error!=null) End("Нет соединения");
                audioLink.bars=signal.Strength;
                Vector3 source=transform.TransformPoint(0,.071f,-.005f)-head.position;
                audioLink.pan=.85f*Vector3.Dot(head.right,source.normalized);
                audioLink.toVR=Mathf.Clamp01(speaker.Evaluate(source.magnitude));
                audioLink.toPC=Mathf.Clamp01(microphone.Evaluate(Vector3.Distance(
                    transform.TransformPoint(0,-.071f,-.005f),head.TransformPoint(mouthOffset))));
            }
            if(notice!=null && Time.unscaledTimeAsDouble>noticeUntil) { notice=null; Refresh(); }
            if(initialMinute>=0)UpdateClock(now);
            int second=(int)(Time.unscaledTimeAsDouble-started);
            if(second!=previousSecond)
            {
                previousSecond=second;
                if(initialMinute<0)UpdateClock(now);
                if(State==CallState.Connected)
                {
                    Duration=$"{second/60:00}:{second%60:00}";
                    subtitle.text=Duration;
                }
            }
            Touch();
        }
        void OnDisable() => End();
    }
}
