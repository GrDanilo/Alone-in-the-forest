using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using static Forest.Phone.PanelUI;

namespace Forest.Phone
{
    public sealed partial class OperatorConsole
    {
        RectTransform chart,header,ring,conversation;
        Text duration,zoomLabel,message;
        float zoom=1, hideAt;
        Vector2 previous;
        bool dragging,full;
        CallState lastState;
        string lastDuration;
        bool testMap;
        void BuildTestChart()
        {
            var zones=System.Array.FindAll(FindObjectsByType<SignalZone>(FindObjectsSortMode.None),
                z=>z.gameObject.scene==gameObject.scene && z.transform.Find("Floor"));
            System.Array.Sort(zones,(a,b)=>a.transform.position.z.CompareTo(b.transform.position.z));
            Label(chart,"ПРОВЕРКА КАЧЕСТВА СВЯЗИ",0,160,1200,54,30,Luna.Blue,true);
            for(int i=0;i<zones.Length;i++)
            {
                var zone=zones[i];
                var tile=Box(chart,"FFFFFF",(i-(zones.Length-1)*.5f)*180,0,176,194);
                tile.color=zone.transform.Find("Floor").GetComponent<Renderer>().sharedMaterial.color;
                Label(tile.transform,zone.strength.ToString(),0,0,160,100,66,"101D26",true);
            }
            Label(chart,"Старт",-(zones.Length-1)*90,-135,170,54,24,Luna.Ink,true);
            Label(chart,"Нет сети",(zones.Length-1)*90,-135,170,54,24,Luna.Ink,true);
            Label(chart,"F2   •   Вернуться в меню после завершения вызова",0,-230,1200,50,21,Luna.Muted);
        }
        void BuildMap()
        {
            testMap=gameObject.scene.name=="TestMap";
            chart=Rect(root,"Карта",0,0,1440,900);
            if(testMap)
            {
                Box(chart,Face.Frame,0,-36,1350,540);
                BuildTestChart();
            }
            else
            {
                var image=chart.gameObject.AddComponent<RawImage>();
                image.texture=map;
                image.raycastTarget=false;
            }
            header=Box(root,Face.Caption,0,-41,0,82).rectTransform;
            header.anchorMin=Vector2.up;
            header.anchorMax=Vector2.one;
            viewTitle=Label(header,testMap?"Тест связи":"Карта местности", -528,0,322,56,28,"FFFFFF",true,TextAnchor.MiddleLeft);
            Button(header,"В меню   ·   F2",-200,0,204,48,ReturnToMenu);
            Button(header,"Читы  ·  F8",-26,0,122,48,TogglePanel,Face.Button,18);
            if(!testMap)
            {
                mapTools=Rect(header,"Масштаб",0,0,900,60);
                Button(mapTools,"−",72,0,52,48,()=>Scale(zoom/1.3f,Vector2.zero));
                zoomLabel=Label(mapTools,"100 %",163,0,126,56,21,Luna.Paper,true);
                Button(mapTools,"+",254,0,52,48,()=>Scale(zoom*1.3f,Vector2.zero));
                Button(mapTools,"Сброс",375,0,145,48,ResetMap);
            }
            Button(header,"Во весь экран",573,0,218,48,()=>Full(true));
            status=Label(root,"",0,-317,1360,50,24,"FFCB82",true);
            message=Label(root,"",0,-375,900,60,24,Luna.Paper,true);
            foreach(var text in new[]{status,message})
            {
                var outline=text.gameObject.AddComponent<Outline>();
                outline.effectDistance=new Vector2(2,-2);
                outline.effectColor=new Color(0,0,.1f,.95f);
            }
            ring=Box(root,Face.Frame,0,0,538,274).rectTransform;
            Box(ring,Face.Caption,0,106,538,62);
            Label(ring,"ВХОДЯЩИЙ ВЫЗОВ",0,106,480,38,19,Luna.Paper,true);
            Label(ring,"Потерявшийся",0,24,490,65,39,Luna.Ink,true);
            Button(ring,"Принять",-122,-70,226,66,phone.Accept,Face.Go,22);
            Button(ring,"Отклонить",122,-70,226,66,()=>phone.End("Вызов отклонён"),Face.Stop,22);
            conversation=Box(root,Face.Caption,0,-385,504,78).rectTransform;
            duration=Label(conversation,"",-102,0,286,50,22,Luna.Paper,true);
            Button(conversation,"Завершить",139,0,192,52,()=>phone.End(),Face.Stop);
            ShowCall();
        }
        void ShowCall()
        {
            ring.gameObject.SetActive(phone.State==CallState.Ringing);
            conversation.gameObject.SetActive(phone.State==CallState.Connected);
            if(lastState!=CallState.Idle && phone.State==CallState.Idle)
            {
                message.text="Вызов завершён";
                hideAt=Time.unscaledTime+3;
            }
            if(phone.State!=CallState.Idle) message.text="";
            lastState=phone.State;
        }
        void Full(bool value)
        {
            full=value;
            header.gameObject.SetActive(!value);
            if(value) { message.text="Esc — вернуть панель"; hideAt=Time.unscaledTime+3; }
        }
        void ResetMap() { Scale(1,Vector2.zero); chart.anchoredPosition=Vector2.zero; }
        void ReturnToMenu()
        {
            if(phone.State!=CallState.Idle)
            {
                message.text="Сначала завершите вызов";
                hideAt=Time.unscaledTime+3;
                return;
            }
            if(loading) return;
            loading=true;
            CloseAudio();
            SceneManager.LoadSceneAsync("Menu");
        }
        void Scale(float next, Vector2 center)
        {
            next=Mathf.Clamp(next,1,10);
            chart.anchoredPosition=center+(chart.anchoredPosition-center)*(next/zoom);
            zoom=next;
            zoomLabel.text=Mathf.RoundToInt(100*zoom)+" %";
        }
        void MapUpdate()
        {
            if(Time.unscaledTime>hideAt) message.text="";
            if(phone.State==CallState.Connected && lastDuration!=phone.Duration)
            {
                lastDuration=phone.Duration;
                duration.text="Разговор   "+lastDuration;
            }
            var key=Keyboard.current;
            if(key!=null)
            {
                if(key.f8Key.wasPressedThisFrame) TogglePanel();
                if(key.escapeKey.wasPressedThisFrame)
                {
                    if(cheats.gameObject.activeSelf) TogglePanel();
                    else Full(false);
                }
                if(key.fKey.wasPressedThisFrame) Full(!full);
                if(!testMap && mode==View.Map && key.homeKey.wasPressedThisFrame) ResetMap();
                if(key.f2Key.wasPressedThisFrame)
                {
                    ReturnToMenu();
                    return;
                }
            }
            Vector2 size=root.rect.size;
            UpdateCheats();
            if(mode!=View.Map)return;
            if(testMap) return;
            float top=full?0:82;
            Vector2 mid=Vector2.down*(top/2);
            size.y-=top;
            var mouse=Mouse.current;
            if(mouse!=null)
            {
                var point=Pointer();
                bool usable=!OverCheats() && point.y<mid.y+size.y/2 && phone.State!=CallState.Ringing &&
                    (phone.State!=CallState.Connected || point.y>-345 || Mathf.Abs(point.x)>252);
                float wheel=mouse.scroll.ReadValue().y;
                if(usable && wheel!=0) Scale(zoom*(wheel>0?1.18f:1/1.18f),point);
                if(mouse.leftButton.wasPressedThisFrame) dragging=usable;
                if(!mouse.leftButton.isPressed) dragging=false;
                if(dragging && !mouse.leftButton.wasPressedThisFrame) chart.anchoredPosition+=point-previous;
                previous=point;
            }
            var natural=new Vector2(map.width,map.height);
            chart.sizeDelta=natural*(zoom*Mathf.Min(size.x/natural.x,size.y/natural.y));
            Vector2 extent=Vector2.Max(Vector2.zero,(chart.sizeDelta-size)/2);
            chart.anchoredPosition=mid+Vector2.Max(-extent,Vector2.Min(extent,chart.anchoredPosition-mid));
        }
    }
}
