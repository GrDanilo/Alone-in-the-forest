using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UI=Forest.Phone.PanelUI;
using Forest.Phone;

namespace Forest.Maps
{
    // All coordinates are in the console's 1440 x 900 reference space, measured from top left.
    public sealed partial class MapDesk : MonoBehaviour
    {
        const Face Active=Face.Selected, Panel=Face.Panel, Normal=Face.Button, Red=Face.Stop;
        const string Accent=Luna.Blue;
        enum Page { Library, Create, Edit, Props, Chart, SaveAs, Confirm, Busy, Recipe }
        Page page;
        RectTransform root,panel;
        Camera desktop;
        Texture2D builtin;
        ForestCatalog catalog;
        MapData map,draft;
        MapWorld world;
        internal DeskAudio effects;
        History history;
        MapBrush brush;
        Action close,starting,confirm,cancel;
        string prompt,note="";
        bool dirty;
        Text footer,entry;
        string nameInput;
        Text cardName;
        enum Field { None, Name, Time }
        Field editing;
        Keyboard keyboard;
        readonly List<Texture2D> previews=new();
        readonly List<(Image box,Face tint,Action click)> buttons=new();
        Action<float> drag;
        Action release;
        float dragX,dragW;
        Vector2 mouse;
        string[] paths;
        int index;
        const int PerPage=6;
        int first => index/PerPage*PerPage;

        internal void Open(RectTransform canvas,Camera screen,Texture2D forest,bool edit,Action back,Action start)
        {
            root=canvas; desktop=screen; builtin=forest;
            close=back; starting=start;
            keyboard=Keyboard.current;
            if(keyboard!=null) keyboard.onTextInput+=Typed;
            Application.wantsToQuit+=Quit;
            Try(()=>{
                catalog=ForestCatalog.Load();
                if(Training.resume!=null)
                {
                    var restore=Training.resume;
                    Training.resume=null;
                    Edit(restore,Training.dirty);
                }
                else if(edit) New();
                else Library();
            });
        }
        bool Quit()
        {
            if(page==Page.Busy) return false;
            if(!dirty) return true;
            Ask("Закрыть приложение и потерять несохранённые изменения?",()=>{dirty=false; Application.Quit();},()=>Show(Page.Edit));
            return false;
        }
        void OnDestroy()
        {
            Application.wantsToQuit-=Quit;
            if(keyboard!=null) keyboard.onTextInput-=Typed;
            FreePreview();
            DisposeView();
            if(panel) Destroy(panel.gameObject);
        }
        void Leave()
        {
            if(panel) { panel.SetParent(null); panel.gameObject.SetActive(false); }
            close();
            Destroy(this);
        }
        void FreePreview()
        {
            foreach(var t in previews) Destroy(t);
            previews.Clear();
        }
        void Try(Action action)
        {
            try { action(); }
            catch(Exception e)
            {
                if(!panel || page==Page.Busy)
                {
                    if(world && view) Show(Page.Edit);
                    else
                    {
                        paths??=new string[]{null};
                        Show(Page.Library);
                    }
                }
                Message(e is EndOfStreamException?"Файл карты обрезан.":e.Message);
            }
        }
        void Message(string value)
        {
            note=value;
            if(footer) footer.text=value;
        }
        void Change() { dirty=true; Message("Есть несохранённые изменения"); }
        void Typed(char c)
        {
            if(editing==Field.Time)
            {
                if(c>='0' && c<='9')
                {
                    if(replaceTime || timeInput==null)timeInput="";
                    replaceTime=false;
                    if(timeInput.Length<4)timeInput+=c;
                }
                else if(c==':' && timeInput?.Length==1)timeInput="0"+timeInput;
                else return;
                DrawTime();
                return;
            }
            if(editing!=Field.Name || !entry || char.IsControl(c) || char.IsSurrogate(c) || nameInput.Length>=48) return;
            nameInput+=c;
            entry.text=nameInput+"│";
        }
        void FinishTyping()
        {
            if(editing==Field.Name && entry)entry.text=nameInput;
            editing=Field.None;
            if(timeEntry)DrawTime();
        }
        void Update()
        {
            if(page==Page.Busy || Mouse.current==null) return;
            Try(InputFrame);
        }
        void InputFrame()
        {
            var m=Mouse.current;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root,m.position.ReadValue(),desktop,out var p);
            mouse=new Vector2(p.x+720,450-p.y);
            var key=Keyboard.current;
            if(page==Page.Recipe && key!=null && key.ctrlKey.isPressed && key.vKey.wasPressedThisFrame)
            {
                PasteRecipe();
                return;
            }
            if(drag!=null)
            {
                if(m.leftButton.isPressed) drag(Mathf.Clamp01((mouse.x-dragX)/dragW));
                else
                {
                    drag=null;
                    var done=release;
                    release=null;
                    done?.Invoke();
                }
                return;
            }
            if(editing!=Field.None && key!=null)
            {
                bool clear=key.ctrlKey.isPressed && key.aKey.wasPressedThisFrame;
                bool back=key.backspaceKey.wasPressedThisFrame;
                if(editing==Field.Time)
                {
                    if(clear || back)
                    {
                        timeInput=clear || string.IsNullOrEmpty(timeInput)?"":timeInput[..^1];
                        replaceTime=false;
                        DrawTime();
                    }
                }
                else
                {
                    if(clear) nameInput="";
                    if(back && nameInput.Length>0) nameInput=nameInput[..^1];
                    entry.text=nameInput+"│";
                    if(cardName) cardName.text=nameInput;
                }
                if(key.enterKey.wasPressedThisFrame || key.numpadEnterKey.wasPressedThisFrame) FinishTyping();
            }
            if(key!=null && key.escapeKey.wasPressedThisFrame && !stroke && !moving)
            {
                if(page==Page.Confirm) cancel();
                else if(page==Page.Library) Leave();
                else if(page==Page.Edit) ExitEditor();
                else if(page==Page.Create) Library();
                else if(page==Page.Recipe) BackFromRecipe();
                else Show(Page.Edit);
                return;
            }
            foreach(var b in buttons)
            {
                bool over=RectTransformUtility.RectangleContainsScreenPoint(b.box.rectTransform,m.position.ReadValue(),desktop);
                Luna.Hover(b.box,b.tint,over,m.leftButton.isPressed);
                if(over && !stroke && !moving) effects?.Point(b.box,m.leftButton.wasPressedThisFrame,b.tint==Face.Go);
                if(over && m.leftButton.wasPressedThisFrame && !stroke && !moving)
                {
                    FinishTyping();
                    b.click();
                    return;
                }
            }
            if(page==Page.Edit) EditFrame(m,key);
        }

        Image Box(float x,float y,float w,float h,Face color=Panel) =>
            UI.Box(panel,color,x+w/2-720,450-y-h/2,w,h);
        Text TextAt(string s,float x,float y,float w,float h,int size=18,string color=Luna.Ink,bool bold=false,bool center=false)
        {
            var t=UI.Label(panel,s,x+w/2-720,450-y-h/2,w,h,size,color,bold,
                center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft);
            t.supportRichText=false;
            t.resizeTextForBestFit=true;
            t.resizeTextMinSize=12;
            t.resizeTextMaxSize=size;
            return t;
        }
        void Button(string text,float x,float y,float w,float h,Action action,Face color=Normal,int size=18)
        {
            var box=Box(x,y,w,h,color);
            buttons.Add((box,color,action));
            bool bright=color==Face.Go || color==Red;
            if(text!="")
            {
                var t=TextAt(text,x+4,y,w-8,h,size,bright?Luna.Paper:Luna.Ink,true,true);
                if(bright) UI.ShadowText(t);
            }
        }
        void ImageAt(Texture texture,float x,float y,float w,float h,int soil=-1)
        {
            if(!texture) return;
            float k=Mathf.Min(w/texture.width,h/texture.height);
            var r=UI.Rect(panel,"Изображение",x+w/2-720,450-y-h/2,texture.width*k,texture.height*k);
            var raw=r.gameObject.AddComponent<RawImage>();
            if(soil>=0)
            {
                var backing=UI.Box(panel,soil==3?"452F21":"344439",r.anchoredPosition.x,r.anchoredPosition.y,r.sizeDelta.x,r.sizeDelta.y);
                r.SetAsLastSibling();
                if(soil==3) raw.color=new Color(.65f,.58f,.52f);
            }
            raw.texture=texture;
            raw.raycastTarget=false;
        }
        Texture Preview(Picture picture)
        {
            if(picture==null) return null;
            var t=picture.Texture();
            previews.Add(t);
            return t;
        }
        void Slider(string title,float y,float value,float low,float high,Action<float> apply,
            bool integer=false,Action done=null,float x=1146,float w=266)
        {
            string Format(float n)=>title+"     "+(integer?n.ToString("0"):n.ToString("0.##"));
            var label=TextAt(Format(value),x,y-2,w,24,17,Luna.Ink,true);
            var box=Box(x,y+25,w,15,Face.Rail);
            var grip=Box(x,y+22,16,22,Face.Grip).rectTransform;
            void Bar(float n) => grip.anchoredPosition=new Vector2(x-720+8+Mathf.InverseLerp(low,high,n)*(w-16),grip.anchoredPosition.y);
            Bar(value);
            buttons.Add((box,Face.Rail,()=>{
                dragX=x; dragW=w;
                release=done;
                drag=f=>{
                    float n=Mathf.Lerp(low,high,f);
                    n=integer?Mathf.Round(n):Mathf.Round(n*100)/100;
                    label.text=Format(n);
                    Bar(n);
                    apply(n);
                };
                drag(Mathf.Clamp01((mouse.x-x)/w));
            }));
        }
        void Show(Page next)
        {
            editing=Field.None;
            timeEntry=null;
            page=next;
            buttons.Clear();
            FreePreview();
            if(panel) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); }
            panel=UI.Rect(root,"Карты",0,0,1440,900);
            if(view) view.enabled=page==Page.Edit;
            if(page==Page.Edit) Box(0,0,1440,900,Face.Panel);
            else if(page==Page.Library || page==Page.Chart)
            {
                Box(0,0,1440,900,Face.Frame);
                Box(0,0,1440,96,Face.Caption);
            }
            else Luna.Desktop(panel);
            switch(page)
            {
                case Page.Library: Cards(); break;
                case Page.Recipe: RecipePanel(); break;
                case Page.Create: case Page.SaveAs: case Page.Props: Properties(); break;
                case Page.Edit: Tools(); break;
                case Page.Chart: Chart(); break;
                case Page.Confirm:
                    Box(310,250,820,360,Face.Frame);
                    Box(310,250,820,52,Face.Caption);
                    TextAt("Редактор карт",334,250,760,52,21,Luna.Paper,true);
                    TextAt(prompt,350,312,740,172,23,Luna.Ink,true,true);
                    if(confirm==null) Button("Понятно",565,510,310,64,cancel);
                    else
                    {
                        Button("Отмена",390,510,310,64,cancel);
                        Button("Подтвердить",740,510,310,64,confirm,Red);
                    }
                    break;
                case Page.Busy:
                    Box(330,330,780,210,Face.Frame);
                    Box(330,330,780,66,Face.Caption);
                    TextAt("ЛЕС   /   ПОДГОТОВКА",400,340,640,55,26,Luna.Paper,true,true);
                    break;
            }
            bool busy=page==Page.Busy;
            if(!busy) Box(4,850,1432,46,Face.Panel);
            footer=TextAt(note,busy?350:24,busy?420:853,busy?740:1392,busy?98:42,18,Luna.Warning,false,true);
        }
        void Ask(string text,Action yes,Action no)
        {
            prompt=text; confirm=yes; cancel=no;
            Show(Page.Confirm);
        }

        void Library(string select=null)
        {
            DisposeView();
            map=null; brush=null; history=null; dirty=false;
            note="";
            Directory.CreateDirectory(MapFile.Folder);
            paths=Directory.GetFiles(MapFile.Folder,"*.aitf").OrderByDescending(File.GetLastWriteTimeUtc)
                .Prepend(null).ToArray();
            index=Math.Max(0,Array.IndexOf(paths,select));
            Show(Page.Library);
        }
        void Cards()
        {
            Luna.Symbol(panel,Emblem.Folder,-664,402,52);
            UI.ShadowText(TextAt("Библиотека карт",98,16,480,64,32,Luna.Paper,true));
            Button("Создать с помощью ИИ",582,22,288,52,OpenRecipe);
            Button("Создать",880,22,160,52,New);
            Button("Импорт",1050,22,160,52,Import);
            Button("В меню",1220,22,170,52,Leave);
            for(int i=first;i<Math.Min(paths.Length,first+PerPage);i++)
            {
                int k=i;
                int x=40+(i%3)*456,y=112+(i-first)/3*284;
                Button("",x,y,440,268,()=>{ index=k; Message(""); Show(Page.Library); },i==index?Active:Face.Group);
                Texture image=builtin;
                string title="Лес    /    встроенная карта";
                if(i!=0)
                {
                    try
                    {
                        var card=MapFile.Load(paths[i],true);
                        title=card.title;
                        image=Preview(card.icon);
                    }
                    catch(Exception) { title="Повреждённая карта"; image=null; }
                }
                Box(x+8,y+8,424,196,Face.Field);
                if(image) ImageAt(image,x+8,y+8,424,196);
                else TextAt("БЕЗ ОБЛОЖКИ",x+8,y+8,424,196,16,Luna.Muted,true,true);
                TextAt(title,x+18,y+208,404,54,23,Luna.Ink,true);
            }
            if(first>0) Button("‹",40,702,66,50,()=>{index=first-PerPage; Show(Page.Library);});
            TextAt($"{1+index/PerPage}  /  {(paths.Length+5)/6}",110,702,92,50,19,Accent,true,true);
            if(first+PerPage<paths.Length) Button("›",208,702,66,50,()=>{index=first+PerPage; Show(Page.Library);});
            if(index>0)
            {
                var path=paths[index];
                Button("Удалить",350,760,168,66,()=>Ask("Удалить выбранную карту из библиотеки?",()=>{
                    File.Delete(path); Library();
                },()=>Show(Page.Library)),Red);
                Button("Экспорт",530,760,182,66,()=>Export(path));
                Button("В редактор",724,760,280,66,()=>Read(path,d=>Edit(d,false)));
            }
            Button("Начать тренировку",1016,760,374,66,()=>{
                if(index==0) Launch(null);
                else Read(paths[index],Launch);
            },Face.Go,22);
        }
        void Read(string path,Action<MapData> next) => StartCoroutine(IO(()=>MapFile.Load(path),next,"Чтение и проверка карты"));
        IEnumerator IO(Func<MapData> action,Action<MapData> next,string label,Action failed=null)
        {
            var origin=page;
            Show(Page.Busy);
            var work=Task.Run(action);
            while(!work.IsCompleted)
            {
                Message(label+new string('·',1+(int)(Time.unscaledTime*4)%5));
                yield return null;
            }
            if(work.IsFaulted)
            {
                failed?.Invoke();
                Show(origin);
                Message("Ошибка файла • "+work.Exception.GetBaseException().Message);
            }
            else Try(()=>next(work.Result));
        }
        void Unique(MapData d,Guid except)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in Directory.EnumerateFiles(MapFile.Folder,"*.aitf"))
            {
                try
                {
                    var card=MapFile.Load(path,nameOnly:true);
                    if(card.id!=except) names.Add(card.title);
                }
                catch(IOException) {}
                catch(InvalidDataException) {}
            }
            string stem=d.title.Trim();
            d.title=stem;
            for(int i=2;names.Contains(d.title);i++)
            {
                string suffix=" ("+i+")";
                d.title=stem[..Math.Min(stem.Length,48-suffix.Length)]+suffix;
            }
        }
        void Import()
        {
            var path=WindowsFiles.Choose();
            if(path==null) return;
            Read(path,d=>{
                if(File.Exists(MapFile.PathFor(d.id))) d.id=Guid.NewGuid();
                Unique(d,Guid.Empty);
                string local=MapFile.PathFor(d.id);
                StartCoroutine(IO(()=>{MapFile.Save(local,d); return d;},_=>{
                    Library(local); Message("Импортировано • "+d.title);
                },"Импорт"));
            });
        }
        void Export(string path)
        {
            var target=WindowsFiles.Choose(true);
            if(target==null) return;
            if(Path.GetFullPath(target).StartsWith(Path.GetFullPath(MapFile.Folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Выберите папку за пределами библиотеки.");
            StartCoroutine(IO(()=>{var d=MapFile.Load(path); MapFile.Save(target,d); return d;},_=>{
                Show(Page.Library); Message("Экспортировано • "+target);
            },"Экспорт"));
        }
        void Save(bool copy=false)
        {
            Directory.CreateDirectory(MapFile.Folder);
            Guid old=map.id;
            string title=map.title;
            if(copy) { map.id=Guid.NewGuid(); map.title=nameInput.Trim(); }
            try
            {
                Unique(map,copy?Guid.Empty:map.id);
                MapFile.Check(map);
                if(map.icon==null) map.icon=Pictures.Capture(view,world,false);
            }
            catch { map.id=old; map.title=title; throw; }
            string path=MapFile.PathFor(map.id);
            var doc=map;
            StartCoroutine(IO(()=>{MapFile.Save(path,doc); return doc;},_=>{
                dirty=false;
                Show(Page.Edit);
                Message("Сохранено • "+map.title+(map.Issues().Count>0?"   /   черновик":""));
            },"Сохранение",()=>{map.id=old; map.title=title;}));
        }
        void Launch(MapData d)
        {
            if(d!=null)
            {
                var issues=d.Issues();
                if(issues.Count>0)
                {
                    var back=world?Page.Edit:Page.Library;
                    Ask(string.Join("\n",issues),null,()=>Show(back));
                    return;
                }
            }
            StartCoroutine(LoadScene(d));
        }
        IEnumerator LoadScene(MapData d)
        {
            Show(Page.Busy);
            Message("1 / 3    Подготовка местности");
            yield return null;
            MapWorld ready=null;
            if(d!=null)
            {
                try
                {
                    ready=new GameObject("Лес").AddComponent<MapWorld>();
                    ready.Build(d,catalog);
                    ready.CheckStarts();
                    ready.Zones();
                    ready.gameObject.SetActive(false);
                }
                catch(Exception e)
                {
                    if(ready) Destroy(ready.gameObject);
                    Show(world?Page.Edit:Page.Library);
                    Message(e.Message);
                    yield break;
                }
                if(world) { Training.resume=map; Training.dirty=dirty; }
                Training.pending=ready;
                DontDestroyOnLoad(ready.gameObject);
            }
            DisposeView();
            starting();
            Message("2 / 3    Загрузка сцены");
            yield return null;
            var operation=SceneManager.LoadSceneAsync(d==null?"SampleScene":"CustomMap");
            while(!operation.isDone)
            {
                Message("3 / 3    Запуск тренировки    "+Mathf.RoundToInt(operation.progress*100)+" %");
                yield return null;
            }
        }
    }
}
