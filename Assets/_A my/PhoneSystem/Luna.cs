using UnityEngine;
using UnityEngine.UI;

namespace Forest.Phone
{
    // One small nine-slice atlas shared by all canvases, including the world-space phone.
    internal enum Face { Panel, Frame, Caption, Group, Field, Button, Hot, Down, Selected, Go, Stop, Rail, Fill, Grip }
    internal enum Emblem { Landscape, Computer, Visor, Folder, Sound, Play }
    internal static class Luna
    {
        public const string Ink="101010",Blue="003C98",Muted="3F526B",Paper="FFFFFF",Warning="9A3100";
        static Sprite[] faces;
        static Sprite[] icons;
        static Texture2D hills;
        const int N=48;
        static Color C(string code)=>PanelUI.Hex(code);

        static void Build()
        {
            int skins=(int)Face.Grip+1, count=skins+(int)Emblem.Play+1;
            var atlas=new Texture2D(N*count,N,TextureFormat.RGBA32,false){name="Luna",wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[N*N*count];
            void Draw(Face id,string line,string top,string mid,string bottom,int radius=5,int border=1)
            {
                Color edge=C(line),a=C(top),b=C(mid),c=C(bottom);
                Color gloss=id==Face.Hot?C("FFC73C"):id==Face.Down?C("879CB2"):Color.white;
                for(int y=0;y<N;y++) for(int x=0;x<N;x++)
                {
                    float t=(float)y/(N-1);
                    float dx=Mathf.Min(x,N-1-x),dy=Mathf.Min(y,N-1-y);
                    float depth=Mathf.Min(dx,dy);
                    if(dx<radius && dy<radius)
                        depth=radius-Mathf.Sqrt((radius-dx)*(radius-dx)+(radius-dy)*(radius-dy));
                    var fill=t<.52f?Color.Lerp(c,b,t/.52f):Color.Lerp(b,a,(t-.52f)/.48f);
                    if(id==Face.Caption) fill=t>.9f?Color.Lerp(a,C("095DE5"),(t-.9f)*10):
                        t<.14f?Color.Lerp(c,b,t/.14f):Color.Lerp(b,a,Mathf.Pow((t-.14f)/.76f,5));
                    if(depth<border) fill=edge;
                    else if(id==Face.Hot && depth<4) fill=gloss;
                    else if(depth<border+1 && id!=Face.Rail)
                        fill=Color.Lerp(fill,gloss,(y>N/2 || x<2)?.6f:.16f);
                    else if(y<=3 && id==Face.Button) fill=Color.Lerp(fill,edge,.16f);
                    fill.a=Mathf.Clamp01(depth+1);
                    pixels[(y*count+(int)id)*N+x]=fill;
                }
            }
            Draw(Face.Panel,"ACA899","ECE9D8","ECE9D8","ECE9D8",2);
            Draw(Face.Frame,"0054E3","ECE9D8","ECE9D8","ECE9D8",7,4);
            Draw(Face.Caption,"0649C5","70A7FE","0860EF","003DBD",6);
            Draw(Face.Group,"789CDE","FFFFFF","E5EFFF","C0D6FE",5);
            Draw(Face.Field,"7F9DB9","F8FAFC","FFFFFF","FFFFFF",1);
            Draw(Face.Button,"003C74","FFFFFF","F7F6F1","D8D4C5");
            Draw(Face.Hot,"003C74","FFFFFF","FFFCF2","F5EAD3");
            Draw(Face.Down,"003C74","C0BBAA","E3E1DA","F6F4EE");
            Draw(Face.Selected,"003C74","B5D6FF","89B9F9","609EF6");
            Draw(Face.Go,"146316","67BA4F","248020","166815",8);
            Draw(Face.Stop,"912719","FF836A","D73B20","B62810");
            Draw(Face.Rail,"8F8F82","BEBBB2","F5F4EB","FFFFFF",1);
            Draw(Face.Fill,"37951B","A5F782","44BD29","50C735",1);
            Draw(Face.Grip,"164681","FDFEFF","CFDFFA","78A8EA",3);
            // Draw the small toolbar illustrations into unused cells of the same atlas.
            void Icon(Emblem e,System.Func<int,int,string> pixel)
            {
                var palette=new System.Collections.Generic.Dictionary<string,Color>();
                for(int y=0;y<N;y++) for(int x=0;x<N;x++)
                {
                    string s=pixel(x,N-1-y);
                    if(s==null) continue;
                    if(!palette.TryGetValue(s,out var color)) palette[s]=color=C(s);
                    pixels[(y*count+skins+(int)e)*N+x]=color;
                }
            }
            Icon(Emblem.Landscape,(x,y)=>{
                if(x<2 || x>45 || y<5 || y>42) return null;
                if(x==2 || x==45 || y==5 || y==42) return "20447B";
                if(x<6 || x>41 || y<9 || y>38) return "FFFFFF";
                if((x-33)*(x-33)+(y-15)*(y-15)<20) return "FFF874";
                if(y>32-x/4) return "5EAE1F";
                if(y>16+Mathf.Abs(17-x)) return y<20?"F8FFFF":"30789D";
                return y<19?"69C1FA":"B5E4FD";
            });
            Icon(Emblem.Computer,(x,y)=>{
                if(y>=36 && y<44 && Mathf.Abs(x-24)<(y<40?7:16)) return y>=42?"576781":"9CAAC0";
                if(x<3 || x>44 || y<4 || y>36) return null;
                if(x==3 || x==44 || y==4 || y==36) return "425472";
                if(x>=36 && x<=39 && y==33) return "318E2F";
                if(x<8 || x>39 || y<8 || y>30) return y<16?"EDF4FF":"B3C3DD";
                if(y>23+Mathf.Sin(x*.15f)*3) return "83B934";
                return x+y<30?"70C9FD":"2B7DE1";
            });
            Icon(Emblem.Visor,(x,y)=>{
                int d=Mathf.Abs(x-24);
                if(y<13 && y>=5 && d<15 && (d>=11 || y<9)) return "344361";
                if(y<12 || y>37 || d>22 || d+Mathf.Abs(y-24)>30 || (d<6 && y>30+d)) return null;
                if(y<14 || d>20 || y>35) return "293858";
                if(y<18 || d>17 || y>32) return "EEF6FF";
                return x+y<42?"4B7DB1":"23375B";
            });
            Icon(Emblem.Folder,(x,y)=>{
                if(x<3 || x>45 || y>41 || y<(x<21?7:13)) return null;
                if(y==41 || x==3 || x==45 || y==(x<21?7:13)) return "AE6011";
                if(y>20-x/10) return y<24?"FFF3A9":"FFCA4C";
                return "E6A02F";
            });
            Icon(Emblem.Sound,(x,y)=>{
                int dy=Mathf.Abs(y-24),dx=x-20;
                if(x>=3 && x<=24 && dy<=Mathf.Max(7,x-7)) return y<22?"FAB43A":"D97B0E";
                float r=Mathf.Sqrt(dy*dy+dx*dx);
                if(x>28 && dy<=dx && (Mathf.Abs(r-14)<2 || Mathf.Abs(r-22)<2)) return "347DE8";
                return null;
            });
            Icon(Emblem.Play,(x,y)=>x>=10 && Mathf.Abs(y-24)*1.6f<41-x?"FFFFFF":null);
            atlas.SetPixels32(pixels);
            atlas.Apply(false,true);
            icons=new Sprite[count-skins];
            for(int i=0;i<icons.Length;i++)
                icons[i]=Sprite.Create(atlas,new Rect((skins+i)*N,0,N,N),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
            faces=new Sprite[skins];
            for(int i=0;i<skins;i++)
            {
                faces[i]=Sprite.Create(atlas,new Rect(i*N,0,N,N),new Vector2(.5f,.5f),100,0,
                    SpriteMeshType.FullRect,new Vector4(9,9,9,9));
                faces[i].name=((Face)i).ToString();
            }
        }
        public static void Symbol(Transform parent,Emblem icon,float x,float y,float size)
        {
            if(faces==null || !faces[0]) Build();
            var image=PanelUI.Rect(parent,icon.ToString(),x,y,size,size).gameObject.AddComponent<Image>();
            image.raycastTarget=false;
            image.sprite=icons[(int)icon];
        }
        public static void Style(Image image,Face face)
        {
            if(faces==null || !faces[0]) Build();
            image.sprite=faces[(int)face];
            image.type=Image.Type.Sliced;
        }
        public static void Hover(Image image,Face face,bool over,bool down)
        {
            if(face==Face.Button || face==Face.Group)
                Style(image,over?(down?Face.Down:Face.Hot):face);
            else
                image.color=over?(down?new Color(.75f,.75f,.75f):new Color(1f,.91f,.72f)):Color.white;
        }

        // Draw an original landscape for the desktop, independent of the loaded map.
        public static void Desktop(Transform parent)
        {
            if(!hills)
            {
                const int w=768,h=432;
                hills=new Texture2D(w,h,TextureFormat.RGB24,false){name="Предгорья",wrapMode=TextureWrapMode.Clamp};
                var data=new Color32[w*h];
                Color sky=C("2163C6"),mist=C("AAD8FC"),grass=C("6EAF28"),sun=C("C3DA42"),shade=C("23701D");
                for(int x=0;x<w;x++)
                {
                    float u=x/(float)w;
                    float far=.33f+.063f*Mathf.Cos(7*u+.55f);
                    float hill=.256f+.08f*Mathf.Sin(5*u-1.6f);
                    for(int y=0;y<h;y++)
                    {
                        float v=y/(float)h;
                        float noise=Mathf.PerlinNoise(u*12,v*21)+.35f*Mathf.PerlinNoise(u*35,v*68);
                        var color=Color.Lerp(mist,sky,(v-.34f)*1.48f);
                        color=Color.Lerp(color,Color.white,Mathf.SmoothStep(0,.92f,(noise-.76f)*3));
                        if(v<far) color=Color.Lerp(grass,sun,v/far*.65f);
                        if(v<hill) color=Color.Lerp(shade,grass,v/hill);
                        if(v<Mathf.Max(hill,far)) color*=.92f+Mathf.PerlinNoise(x*.9f,y*.25f)*.16f;
                        data[y*w+x]=color;
                    }
                }
                hills.SetPixels32(data);
                hills.Apply(false,true);
            }
            var r=PanelUI.Rect(parent,"Рабочий стол",0,0,0,0);
            r.anchorMin=Vector2.zero; r.anchorMax=Vector2.one;
            var raw=r.gameObject.AddComponent<RawImage>();
            raw.raycastTarget=false;
            raw.texture=hills;
        }
    }
}
