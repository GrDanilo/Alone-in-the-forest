using UnityEngine;
using UnityEngine.UI;

namespace Forest.Phone
{
    internal static class PanelUI
    {
        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#"+hex,out var c);
            return c;
        }
        public static RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
        {
            var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            r.gameObject.layer=parent.gameObject.layer;
            r.SetParent(parent,false);
            r.sizeDelta=new Vector2(width,height);
            r.anchoredPosition=new Vector2(x,y);
            return r;
        }
        public static Image Box(Transform parent,string color,float x,float y,float w,float h)
        {
            var box=Rect(parent,"Panel",x,y,w,h).gameObject.AddComponent<Image>();
            box.color=Hex(color);
            box.raycastTarget=false;
            return box;
        }
        public static Image Box(Transform parent,Face face,float x,float y,float w,float h)
        {
            var box=Box(parent,Luna.Paper,x,y,w,h);
            Luna.Style(box,face);
            return box;
        }
        static Font font;
        public static Text Label(Transform parent,string value,float x,float y,float w,float h,int size,
            string color=Luna.Ink,bool bold=false,TextAnchor anchor=TextAnchor.MiddleCenter)
        {
            var label=Rect(parent,"Label",x,y,w,h).gameObject.AddComponent<Text>();
            if(!font)
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                font=Font.CreateDynamicFontFromOSFont(new[]{"Tahoma","Arial"},18);
#endif
                if(!font) font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            label.font=font;
            label.fontSize=size;
            label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            label.alignment=anchor;
            label.supportRichText=false;
            label.color=Hex(color);
            label.text=value;
            label.raycastTarget=false;
            return label;
        }
        public static void ShadowText(Text text)
        {
            var shadow=text.gameObject.AddComponent<Shadow>();
            shadow.effectColor=new Color(0,0,.12f,.72f);
            shadow.effectDistance=new Vector2(1,-1);
        }
    }
}
