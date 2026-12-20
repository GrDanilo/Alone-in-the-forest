using System;
using UnityEngine;
using UnityEngine.UI;
using UI=Forest.Phone.PanelUI;
using Forest.Phone;

namespace Forest.Maps
{
    public sealed partial class MapDesk
    {
        static readonly string[] Names={"Поднять","Опустить","Сгладить","Выровнять","Задать высоту","Пипетка высоты",
            "Текстуры","Одно дерево","Посадить лес","Убрать деревья","Трава","Стереть траву",
            "Выбор и перенос","Старт игрока","Сотовая связь","Эвакуация","3D-объекты","Звуки","Стены","Небо и свет"};
        static readonly string[] Soils={"Луг","Разнотравье","Сухая земля","Тропа"};
        static readonly string[] Species={"Малая ель","Средняя ель","Высокая ель","Сухостой"};
        static readonly string[] Sides={"Все стороны","Север","Восток","Юг","Запад"};
        int side,baseLayer;
        float startLevel;
        Picture pendingIcon;
        int pendingCharge;
        Text timeEntry;
        string timeInput;
        bool replaceTime;

        void ReadTime(int minute)
        {
            timeInput=minute<0?null:$"{minute/60:00}{minute%60:00}";
        }
        void DrawTime()
        {
            string value=timeInput==null?"Авто":timeInput.PadRight(4,'_').Insert(2,":");
            timeEntry.text=editing==Field.Time?value+"│":value;
        }
        void TimeField(int x,int y)
        {
            TextAt("Время телефона, ЧЧ:ММ",x,y,210,44,17,Luna.Ink,true);
            Button("",x+216,y,110,44,()=>{
                editing=Field.Time;
                replaceTime=true;
                DrawTime();
            },Face.Field);
            timeEntry=TextAt("",x+218,y,106,44,22,Accent,true,true);
            DrawTime();
            Button("Как на ПК",x+334,y,102,44,()=>{timeInput=null; DrawTime();},Normal,16);
        }
        bool TryTime(out int minute)
        {
            minute=-1;
            if(timeInput==null)return true;
            if(timeInput.Length!=4 || !int.TryParse(timeInput,out int digits) || digits/100>23 || digits%100>59)
            {
                Message("Введите время от 00:00 до 23:59 или выберите «Как на ПК».");
                editing=Field.Time;
                replaceTime=true;
                DrawTime();
                return false;
            }
            minute=digits/100*60+digits%100;
            return true;
        }

        void New()
        {
            draft=new MapData();
            ReadTime(draft.phoneMinute);
            baseLayer=0; startLevel=10;
            nameInput=draft.title;
            Message("");
            Show(Page.Create);
        }
        void Props(bool copy)
        {
            pendingIcon=map.icon;
            pendingCharge=map.phoneCharge;
            ReadTime(map.phoneMinute);
            nameInput=map.title+(copy?" копия":"");
            if(nameInput.Length>48) nameInput=nameInput[..48];
            Show(copy?Page.SaveAs:Page.Props);
        }
        void Properties()
        {
            bool create=page==Page.Create,copy=page==Page.SaveAs;
            Box(124,32,1192,814,Face.Frame);
            Box(124,32,1192,72,Face.Caption);
            Luna.Symbol(panel,Emblem.Landscape,-552,382,44);
            UI.ShadowText(TextAt(create?"Новая местность":copy?"Сохранить копию":"Свойства карты",208,35,1040,66,29,Luna.Paper,true));
            Box(160,134,1120,570);
            TextAt("НАЗВАНИЕ     /     до 48 знаков   •   Ctrl+A для очистки",210,164,960,32,17,Accent,true);
            Button("",210,208,1010,58,()=>{editing=Field.Name; entry.text=nameInput+"│";},Face.Field);
            entry=TextAt(nameInput,230,208,970,58,24);
            if(create)
            {
                Slider("Ширина, м",290,draft.width,100,800,v=>draft.width=(int)v,true,null,210,436);
                Slider("Длина, м",354,draft.length,100,800,v=>draft.length=(int)v,true,null,210,436);
                Slider("Макс. высота, м",418,draft.ceiling,10,200,v=>draft.ceiling=(int)v,true,()=>{
                    startLevel=Math.Min(startLevel,draft.ceiling); Show(Page.Create);
                },210,436);
                Slider("Начальная высота, м",482,startLevel,0,draft.ceiling,v=>startLevel=v,false,null,210,436);
                ChargeSlider(546,210,draft.phoneCharge,v=>draft.phoneCharge=v);
                TimeField(210,634);
                TextAt("ОСНОВА ПОВЕРХНОСТИ",730,282,450,40,18,Accent,true);
                for(int i=0;i<4;i++)
                {
                    int k=i,x=730+i%2*238,y=330+i/2*114;
                    Button("",x,y,224,108,()=>{baseLayer=k; Show(Page.Create);},baseLayer==i?Active:Normal);
                    ImageAt(catalog.soils[Math.Min(i,2)],x+8,y+6,208,65,i);
                    TextAt(Soils[i],x,y+71,224,34,17,Luna.Ink,true,true);
                }
                SkyPicker(draft,730,562,462);
            }
            else
            {
                Box(210,308,448,334,Face.Field);
                ImageAt(Preview(pendingIcon),220,318,428,244);
                cardName=TextAt(nameInput,228,570,412,60,23,Luna.Ink,true,true);
                TextAt($"{map.width} × {map.length} м    /    до {map.ceiling} м\nДеревьев  {map.trees.Count}     Объектов  {map.objects.Count}",
                    712,286,480,80,22,Accent);
                if(!copy)
                {
                    Button("Загрузить обложку",712,380,454,55,()=>{
                        string path=WindowsFiles.Choose(picture:true);
                        if(path!=null) { pendingIcon=Pictures.Import(path,384); Show(Page.Props); }
                    });
                    Button("Снимок текущего вида",712,449,454,55,()=>{
                        pendingIcon=Pictures.Capture(view,world,false); Show(Page.Props);
                    });
                    TimeField(712,634);
                    ChargeSlider(536,712,pendingCharge,v=>pendingCharge=v);
                }
                else
                {
                    TextAt($"Начальный заряд телефона VR-игрока     {map.phoneCharge} %",712,448,480,60,19);
                    TextAt("Время телефона     "+(timeInput?.Insert(2,":")??"Как на ПК"),712,510,480,60,19);
                }
            }
            Button("Отмена",160,746,270,66,()=>{ if(create) Library(); else Show(Page.Edit); });
            if(create)Button("Создать с помощью ИИ",454,746,420,66,OpenRecipe,Active);
            Button(create?"Создать":copy?"Сохранить копию":"Применить",898,746,382,66,()=>{
                if(string.IsNullOrWhiteSpace(nameInput)) { Message("Введите название карты."); return; }
                if(!TryTime(out int minute))return;
                if(create)
                {
                    draft.phoneMinute=minute;
                    draft.title=nameInput.Trim();
                    draft.Allocate(startLevel,baseLayer);
                    Edit(draft,true);
                    draft=null;
                }
                else if(copy) Save(true);
                else
                {
                    var icon=map.icon;
                    string title=map.title;
                    int charge=map.phoneCharge;
                    int oldMinute=map.phoneMinute;
                    history.Add(()=>{
                        (icon,map.icon)=(map.icon,icon);
                        (title,map.title)=(map.title,title);
                        (charge,map.phoneCharge)=(map.phoneCharge,charge);
                        (oldMinute,map.phoneMinute)=(map.phoneMinute,oldMinute);
                    },900000);
                    map.phoneCharge=pendingCharge;
                    map.phoneMinute=minute;
                    map.title=nameInput.Trim();
                    map.icon=pendingIcon;
                    Change(); Show(Page.Edit);
                }
            },Face.Go,22);
        }
        void ChargeSlider(int y,int x,int value,Action<int> change)
        {
            Slider("Начальный заряд телефона VR-игрока, %",y,value,0,100,v=>change((int)v),true,null,x,436);
            TextAt("При 0 % телефон будет выключен.",x,y+44,456,32,16,Luna.Muted);
        }
        void Chart()
        {
            TextAt("Карта РПСР",38,16,600,64,32,Luna.Paper,true);
            Box(36,114,920,710);
            if(map.chart!=null) ImageAt(Preview(map.chart),46,124,900,690);
            else TextAt("Изображение ещё не создано",80,400,830,70,25,Accent,true,true);
            TextAt($"Север сверху   •   {map.width} × {map.length} м",990,112,426,52,22,Accent,true);
            TextAt("Белый крест на зелёном круге — эвакуация. Коричневые горизонтали идут через 5 м.",990,522,406,94,18,Luna.Muted);
            TextAt(map.chart==null?"Загрузите изображение или сделайте снимок сверху.":
                $"{map.chart.width} × {map.chart.height} пикс.\n"+(map.stale?"Устарела после изменений.":"Пропорции совпадают.")+
                "\nСверьте углы и ориентиры с видом сверху.",990,178,400,142,20);
            Button("Сгенерировать сверху",990,352,406,64,()=>SetChart(Pictures.Capture(view,world,true)),Active);
            Button("Загрузить PNG или JPG",990,432,406,64,()=>{
                string path=WindowsFiles.Choose(picture:true);
                if(path!=null)
                {
                    var picture=Pictures.Import(path,2048);
                    if(!map.Fits(picture)) { Message("Проверьте размеры и пропорции карты.");return; }
                    ReplaceChart(picture,false);
                }
            });
            Button("Вернуться в редактор",990,752,406,66,()=>Show(Page.Edit));
        }
        void SetChart(Picture picture)
            =>ReplaceChart(picture,true);
        void ReplaceChart(Picture picture,bool generated)
        {
            if(!map.Fits(picture)) { Message("Пропорции не совпадают с границами карты или сторона меньше 64 пикс."); return; }
            var old=map.chart;
            bool stale=map.stale;
            bool auto=map.automaticChart;
            history.Add(()=>{ (map.chart,old)=(old,map.chart); (map.stale,stale)=(stale,map.stale);
                (map.automaticChart,auto)=(auto,map.automaticChart); },
                Math.Max(old?.rgb.Length??0,picture.rgb.Length));
            map.chart=picture; map.stale=false; map.automaticChart=generated;
            Change(); Show(Page.Chart);
        }

        void Tools()
        {
            Box(0,0,1440,72,Face.Caption);
            Button("Библиотека",12,12,142,48,ExitEditor);
            Button("Сохранить",162,12,140,48,()=>Save(),Active);
            Button("Сохранить как",310,12,164,48,()=>Props(true));
            Button("Свойства",482,12,132,48,()=>Props(false));
            Button("Карта РПСР",622,12,154,48,()=>Show(Page.Chart));
            Button("Отмена",796,12,108,48,()=>Undo(false));
            Button("Повтор",912,12,108,48,()=>Undo(true));
            Button(view.orthographic?"Перспектива":"Вид сверху",1040,12,168,48,Top);
            Button("Тренировка",1216,12,212,48,()=>Launch(map),Face.Go);
            Box(0,82,210,762);
            Box(1126,82,314,762);
            Box(0,82,210,44,Face.Group);
            Box(1126,82,314,58,Face.Group);
            Box(218,122,900,652,Face.Field);
            TextAt("ИНСТРУМЕНТЫ",16,90,180,34,16,Accent,true);
            for(int i=0;i<Names.Length;i++)
            {
                Tool t=(Tool)i;
                Button(Names[i],10,130+i*35+(i>=6?5:0)+(i>=12?5:0),190,32,()=>{
                    brush.tool=t;
                    if(t>=Tool.Select && t<Tool.Walls) { zonesVisible=true; Markers(); }
                    Show(Page.Edit);
                },brush.tool==t?Active:Normal,16);
            }
            TextAt(map.title,228,82,420,40,21,Luna.Ink,true);
            Button(zonesVisible?"Скрыть зоны":"Показать зоны",658,86,146,32,()=>{
                zonesVisible=!zonesVisible;
                Markers(); Show(Page.Edit);
            },Normal,15);
            TextAt($"{map.width} × {map.length} м   /   +Z север",818,82,286,40,17,Accent);
            var screen=UI.Rect(panel,"3D",ViewX+ViewW/2-720,450-ViewY-ViewH/2,ViewW,ViewH);
            screen.gameObject.AddComponent<RawImage>().texture=view.targetTexture;
            TextAt("ПКМ  обзор     WASD  полёт     Q / E  высота     Shift  быстрее     СКМ  сдвиг     Колесо  масштаб\nЛКМ  применить     F  фокус     Ctrl+Z / Y  история     Ctrl+S  сохранить     Esc  выход",
                224,776,892,65,17,Luna.Muted,false,true);
            TextAt(Names[(int)brush.tool],1146,94,274,42,23,Accent,true);
            Parameters();
        }

        void Parameters()
        {
            var b=brush;
            if(b.tool==Tool.Walls) { Walls(); return; }
            if(b.tool==Tool.Light) { LightPanel(); return; }
            if(b.tool==Tool.Model || b.tool==Tool.Speaker) { Palette(b.tool==Tool.Model); return; }
            if(b.tool>=Tool.Select) { Inspector(); return; }
            if(b.tool==Tool.Sample) { Hint("Щёлкните по местности, чтобы взять высоту для следующего мазка."); return; }
            if(b.tool!=Tool.Tree)
            {
                Slider("Радиус, м",152,b.radius,2,70,v=>b.radius=v);
                Button(b.square?"Форма   /   квадрат":"Форма   /   круг",1146,208,266,42,()=>{b.square=!b.square; Show(Page.Edit);});
            }
            if(b.tool==Tool.Tree || b.tool==Tool.Forest)
            {
                TextAt("ВИДЫ   /   можно смешивать",1146,266,266,40,16,Accent,true);
                for(int i=0;i<4;i++)
                {
                    int bit=1<<i;
                    Button(Species[i],1146,316+i*44,266,38,()=>{
                        if(b.species!=bit) b.species^=bit; Show(Page.Edit);
                    },(b.species&bit)!=0?Active:Normal);
                }
                Slider("Шаг, м",508,b.spacing,1,16,v=>b.spacing=v);
                Slider("Масштаб от",562,b.min,.4f,b.max,v=>b.min=v,false,()=>Show(Page.Edit));
                Slider("Масштаб до",616,b.max,b.min,2,v=>b.max=v,false,()=>Show(Page.Edit));
                if(b.tool==Tool.Forest) Slider("Плотность",670,b.density,1,16,v=>b.density=v,true);
                Hint("Поворот случайный. Лимит на карту — 20 000 деревьев.");
                return;
            }
            if(b.tool==Tool.ClearTrees) { Hint("Стирает все виды деревьев в пределах кисти."); return; }
            Slider("Сила",268,b.strength,.02f,1,v=>b.strength=v);
            Slider("Мягкость",326,b.softness,0,1,v=>b.softness=v);
            if(b.tool==Tool.Level) Slider("Высота, м",390,b.level,0,map.ceiling,v=>b.level=v);
            if(b.tool==Tool.Flatten) Hint("Кисть выравнивает площадку по высоте начала мазка.");
            if(b.tool==Tool.Paint)
            {
                for(int i=0;i<4;i++)
                {
                    int k=i,x=1146+i%2*136,y=390+i/2*112;
                    Button("",x,y,130,106,()=>{b.soil=k; Show(Page.Edit);},b.soil==k?Active:Normal);
                    ImageAt(catalog.soils[Math.Min(i,2)],x+6,y+5,118,64,i);
                    TextAt(Soils[i],x,y+70,130,34,16,Luna.Ink,true,true);
                }
                int soil=b.soil;
                float old=map.tiles[soil];
                Slider("Повтор, м",632,old,.5f,50,v=>map.tiles[soil]=v,false,()=>{
                    bool stale=map.stale;
                    history.Add(()=>{(old,map.tiles[soil])=(map.tiles[soil],old); (stale,map.stale)=(map.stale,stale); world.Tiles();});
                    map.stale=true; world.Tiles(); Change(); Show(Page.Edit);
                });
                Button("Заполнить всю карту",1146,704,266,48,()=>{
                    b.Begin(default); b.Apply(default,1,true); b.End(history); Change();
                });
            }
            if(b.tool==Tool.Grass || b.tool==Tool.Mow)
            {
                ImageAt(catalog.grass,1146,390,266,132);
                Button("Луговая",1146,536,266,44,()=>{b.grass=0; Show(Page.Edit);},b.grass==0?Active:Normal);
                Button("Сухая высокая",1146,590,266,44,()=>{b.grass=1; Show(Page.Edit);},b.grass==1?Active:Normal);
                Slider("Плотность",660,b.density,1,16,v=>b.density=v,true);
            }
        }
        void Hint(string text)=>TextAt(text,1146,744,266,88,17,Luna.Muted);
        void Walls()
        {
            for(int i=0;i<5;i++)
            {
                int k=i;
                Button(Sides[i],1146,150+44*i,266,38,()=>{side=k; Show(Page.Edit);},i==side?Active:Normal);
            }
            ImageAt(Preview(map.walls[Math.Max(0,side-1)])??catalog.forest,1146,380,266,104);
            void Set(Picture picture)
            {
                var old=(Picture[])map.walls.Clone();
                int cost=picture?.rgb.Length??0;
                for(int i=0;i<4;i++) if(side==0 || i==side-1) cost+=old[i]?.rgb.Length??0;
                history.Add(()=>{(old,map.walls)=(map.walls,old); world.RefreshWalls();},Math.Max(4096,cost));
                for(int i=0;i<4;i++) if(side==0 || i==side-1) map.walls[i]=picture;
                world.RefreshWalls(); Change(); Show(Page.Edit);
            }
            Button("PNG / JPG",1146,498,128,44,()=>{
                var path=WindowsFiles.Choose(picture:true);
                if(path!=null) Set(Pictures.Import(path,2048));
            });
            Button("Лес",1284,498,128,44,()=>Set(null));
            float height=map.wallHeight,offset=map.wallOffset,repeat=map.repeat;
            void UpdateWall()
            {
                history.Add(()=>{
                    (map.wallHeight,height)=(height,map.wallHeight);
                    (map.wallOffset,offset)=(offset,map.wallOffset);
                    (map.repeat,repeat)=(repeat,map.repeat);
                    world.RefreshWalls();
                });
                world.RefreshWalls(); Change(); Show(Page.Edit);
            }
            Slider("Высота, м",560,height,5,120,v=>map.wallHeight=v,false,UpdateWall);
            Slider("Смещение, м",618,offset,-50,20,v=>map.wallOffset=v,false,UpdateWall);
            Slider("Частота повторов",676,repeat,.25f,8,v=>map.repeat=v,false,UpdateWall);
            Hint("Размеры общие для всех стен. Для стыка с землёй задайте смещение около −3 м.");
        }
    }
}

