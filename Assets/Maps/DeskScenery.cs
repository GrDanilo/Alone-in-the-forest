using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Forest.Phone;

namespace Forest.Maps
{
    public sealed partial class MapDesk
    {
        int prop,sound;
        static string MediaFolder=>Path.Combine(Application.persistentDataPath,"MapMedia");
        static string ChooseMedia(bool collection,string filter=null)
        {
            if(collection)Directory.CreateDirectory(MediaFolder);
            return WindowsFiles.Choose(picture:filter==null,filter:filter,folder:collection?MediaFolder:null);
        }

        // Only a file explicitly picked by this user is eligible for the local shelf.
        // Never unpack files from a received map or use a name embedded in a map as a path.
        void RememberMedia(string source)
        {
            if(Path.GetDirectoryName(source).Equals(MediaFolder,StringComparison.OrdinalIgnoreCase))return;
            try
            {
                Directory.CreateDirectory(MediaFolder);
                var name=Path.GetFileNameWithoutExtension(source);
                var ext=Path.GetExtension(source).ToLowerInvariant();
                if(ext!=".png" && ext!=".jpg" && ext!=".jpeg" && ext!=".wav" && ext!=".obj")return;
                using var input=File.OpenRead(source);
                if(input.Length>32*1024*1024)return;
                using var sha=System.Security.Cryptography.SHA256.Create();
                string id=BitConverter.ToString(sha.ComputeHash(input),0,6).Replace("-","");
                string path=Path.Combine(MediaFolder,name[..Math.Min(name.Length,50)]+"_"+id+ext);
                if(File.Exists(path))return;
                input.Position=0;
                using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                input.CopyTo(output);
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException)
            { Message("Ресурс добавлен только в карту. Не удалось записать коллекцию."); }
        }

        void ChangeWeather(MapData d,Weather old,bool redraw)
        {
            if(d==map)
            {
                history.Add(()=>{
                    (old,d.weather)=(d.weather,old);
                    world.UpdateLight();
                },old.panorama==d.weather.panorama?4096:Math.Max(old.panorama?.rgb.Length??0,d.weather.panorama?.rgb.Length??0));
                Change();
                world.UpdateLight();
            }
            if(redraw)Show(page);
        }

        void SkyPicker(MapData d,int x,int y,int width)
        {
            void Switch(int by)
            {
                var old=d.weather;
                int count=Media.Skies.Length;
                int next=old.sky+by;
                int first=old.panorama==null?0:-1;
                d.weather.sky=next>=count?first:next<first?count-1:next;
                ChangeWeather(d,old,true);
            }
            void Open(bool collection)
            {
                string path=ChooseMedia(collection);
                if(path==null)return;
                var image=Pictures.Import(path,4096);
                if(image.width!=image.height*2){Message("Для неба нужна панорама 2:1, например 4096 × 2048.");return;}
                var old=d.weather;
                d.weather.sky=-1;d.weather.panorama=image;
                ChangeWeather(d,old,true);
                RememberMedia(path);
            }
            TextAt("НЕБО    /    панорама 2:1",x,y,width,28,16,Accent,true);
            Button("‹",x,y+32,38,38,()=>Switch(-1));
            TextAt(d.weather.sky<0?"Своя панорама":Media.Skies[d.weather.sky],x+40,y+32,width-80,38,17,Luna.Ink,true,true);
            Button("›",x+width-38,y+32,38,38,()=>Switch(1));
            Button("PNG / JPG",x,y+78,width/2-4,38,()=>Open(false),Normal,16);
            Button("Коллекция",x+width/2+4,y+78,width/2-4,38,()=>Open(true),Normal,16);
        }

        void LightPanel()
        {
            SkyPicker(map,1146,152,266);
            var original=map.weather;
            void Adjust(string name,int y,float value,float min,float max,Action<float> apply)
            {
                Slider(name,y,value,min,max,n=>{apply(n); world.UpdateLight();},false,
                    ()=>ChangeWeather(map,original,true));
            }
            TextAt("СОЛНЦЕ",1146,284,266,32,17,Accent,true);
            Adjust("Наклон, °",324,original.pitch,-90,90,n=>map.weather.pitch=n);
            Adjust("Поворот, °",380,original.yaw,0,360,n=>map.weather.yaw=n);
            Adjust("Яркость",436,original.intensity,0,5,n=>map.weather.intensity=n);
            Adjust("Красный",492,original.color.r,0,1,n=>map.weather.color.r=n);
            Adjust("Зелёный",548,original.color.g,0,1,n=>map.weather.color.g=n);
            Adjust("Синий",604,original.color.b,0,1,n=>map.weather.color.b=n);
            var sample=Box(1146,660,266,26,Face.Field);
            sample.color=map.weather.color;
            void Preset(Weather value)
            {
                value.panorama=original.panorama;
                map.weather=value;
                ChangeWeather(map,original,true);
            }
            Button("День",1146,700,129,40,()=>Preset(Weather.Day),Normal,16);
            Button("Ночь",1283,700,129,40,()=>Preset(Weather.Night),Normal,16);
            Hint("Яркость меняет и свет, и небо. При нуле местность освещают только местные источники света.");
        }

        string AssetName(bool model,int id)
        {
            if(model)return id>=0?Media.Props[id]:map.models[-1-id].name;
            return id>=0?Media.Sounds[id]:map.audio[-1-id].name;
        }

        void ImportAsset(bool model,bool collection)
        {
            string path=ChooseMedia(collection,model?"Модели Wavefront OBJ\0*.obj\0\0":"Звук WAV\0*.wav\0\0");
            if(path==null)return;
            int id;
            if(model)
            {
                var g=Media.Obj(path);
                id=map.models.FindIndex(v=>v.points.SequenceEqual(g.points) && v.indices.SequenceEqual(g.indices));
                if(id<0)
                {
                    id=map.models.Count;
                    map.models.Add(g);
                    try { MapFile.Check(map); }
                    catch { map.models.RemoveAt(id);throw; }
                    Change();
                }
                prop=-1-id;
            }
            else
            {
                var a=Media.Wave(path);
                id=map.audio.FindIndex(v=>v.rate==a.rate && v.mono.SequenceEqual(a.mono));
                if(id<0)
                {
                    id=map.audio.Count;
                    map.audio.Add(a);
                    try { MapFile.Check(map); }
                    catch { map.audio.RemoveAt(id);throw; }
                    Change();
                }
                sound=-1-id;
            }
            RememberMedia(path);
            Show(Page.Edit);
        }
        void Palette(bool model)
        {
            int built=model?Media.Props.Length:Media.Sounds.Length;
            int count=built+(model?map.models.Count:map.audio.Count);
            int id=model?prop:sound;
            int index=id>=0?id:built-1-id;
            void Select(int n)
            {
                n=(n+count)%count;
                int entry=n<built?n:built-1-n;
                if(model)prop=entry;else sound=entry;
                Show(Page.Edit);
            }
            Button("‹",1146,154,40,42,()=>Select(index-1));
            Button("›",1372,154,40,42,()=>Select(index+1));
            TextAt($"{index+1} / {count}",1190,154,178,42,17,Accent,true,true);
            int rows=model?7:6;
            int step=model?38:44;
            int first=index/rows*rows;
            for(int i=first;i<Math.Min(count,first+rows);i++)
            {
                int k=i;
                Button(AssetName(model,i<built?i:built-1-i),1146,206+(i-first)*step,266,step-5,()=>Select(k),i==index?Active:Normal,16);
            }
            Button(model?"Загрузить OBJ":"Загрузить WAV",1146,482,266,44,()=>ImportAsset(model,false));
            Button("Из коллекции",1146,534,266,44,()=>ImportAsset(model,true));
            if(!model)
                Button("Прослушать · до 10 с",1146,586,266,42,()=>effects.Preview(world.Clip(sound),.65f),Normal,16);
            TextAt(model?"Выберите модель и щёлкните по земле. OBJ загружается без текстур, с Mesh Collider.":
                "Щёлкните по земле. В тренировке звук повторяется и затихает с расстоянием. WAV, моно или стерео.",
                1146,638,266,104,17,Luna.Muted);
            Hint("Стрелки листают все ресурсы. Загруженные файлы доступны и на других картах через коллекцию.");
        }

        Marker SceneryAt(Kind kind,Vector3 p)
        {
            bool model=kind==Kind.Model;
            return new Marker{kind=kind,x=p.x,z=p.z,asset=model?prop:sound,scale=1,
                offset=model?0:1.5f,size=model && prop==0?new Vector3(20,1,20):Vector3.one,
                volume=.65f,range=35};
        }
        void ItemInspector(int index,Marker original)
        {
            var o=original;
            void Adjust(string name,int y,float v,float min,float max,Action<float> set)
            {
                Slider(name,y,v,min,max,n=>{set(n);map.objects[index]=o;Markers();},false,()=>Commit(original));
            }
            Adjust("От земли, м",306,o.offset,-100,100,v=>o.offset=v);
            void Nudge(float step)
            {
                o.offset=Mathf.Clamp(o.offset+step,-100,100);
                map.objects[index]=o;
                Commit(original);
            }
            Button("Ниже на 10 см",1146,559,130,30,()=>Nudge(-.1f),Normal,15);
            Button("Выше на 10 см",1282,559,130,30,()=>Nudge(.1f),Normal,15);
            if(o.kind==Kind.Speaker)
            {
                Adjust("Громкость, %",360,100*o.volume,0,100,v=>o.volume=v/100);
                Adjust("Дальность, м",414,o.range,1,500,v=>o.range=v);
                Button("Прослушать · до 10 с",1146,486,266,44,()=>effects.Preview(world.Clip(o.asset),o.volume),Normal,16);
                Hint("Синий маркер — источник звука. Прослушивание на ПК без учёта расстояния.");
                return;
            }
            Adjust("Поворот Y, °",358,o.yaw,0,360,v=>o.yaw=v);
            if(o.Water)
            {
                Adjust("Ширина, м",410,o.size.x,1,map.width,v=>o.size.x=v);
                Adjust("Длина, м",462,o.size.z,1,map.length,v=>o.size.z=v);
                Hint("Вода горизонтальна. Опора на 0,5 м ниже поверхности. Для погружения углубите дно.");
            }
            else
            {
                Adjust("Наклон X, °",410,o.pitch,-180,180,v=>o.pitch=v);
                Adjust("Крен Z, °",462,o.roll,-180,180,v=>o.roll=v);
                Adjust("Масштаб",514,o.scale,.05f,20,v=>o.scale=v);
                Hint("Жёлтая стрелка поворачивает. Неосязаемый объект пропускает игрока.");
            }
            Button((o.intangible?"[X]":"[  ]")+"  Неосязаемый",1146,592,266,46,()=>{
                o.intangible=!o.intangible;
                map.objects[index]=o;
                Commit(original);
            },o.intangible?Active:Normal,17);
        }
    }
}
