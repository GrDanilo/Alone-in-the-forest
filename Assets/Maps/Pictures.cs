using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Forest.Maps
{
    public static class Pictures
    {
        public static Camera View(Transform parent)
        {
            var c=new GameObject("Камера редактора").AddComponent<Camera>();
            c.transform.SetParent(parent,false);
            c.GetUniversalAdditionalCameraData().allowXRRendering=false;
            c.allowHDR=false;
            c.cullingMask=~(1<<30);
            c.farClipPlane=2500;
            c.nearClipPlane=.15f;
            c.depth=-20;
            return c;
        }

        public static Picture Capture(Camera view,MapWorld world,bool chart)
        {
            var camera=View(world.transform);
            camera.enabled=false;
            camera.CopyFrom(view);
            camera.enabled=false;
            camera.cullingMask&=~(1<<MapWorld.Helpers);
            int w=384,h=Mathf.Clamp(Mathf.RoundToInt(w/view.aspect),1,384);
            float trees=world.terrain.treeDistance;
            float grass=world.terrain.detailObjectDistance;
            bool vegetation=world.terrain.drawTreesAndFoliage;
            var previous=RenderTexture.active;
            RenderTexture rt=null;
            try
            {
                if(chart)
                {
                    world.ApplyLight(Weather.Day);
                    camera.cullingMask&=~(1<<MapWorld.Walls);
                    camera.orthographic=true;
                    var m=world.map;
                    camera.orthographicSize=m.length*.5f;
                    camera.transform.SetPositionAndRotation(new Vector3(m.width*.5f,m.ceiling+90,m.length*.5f),
                        Quaternion.Euler(90,0,0));
                    float scale=2048f/Math.Max(m.width,m.length);
                    w=Mathf.RoundToInt(m.width*scale);
                    h=Mathf.RoundToInt(m.length*scale);
                    // Upright LOD billboards disappear in a vertical projection.
                    world.terrain.drawTreesAndFoliage=false;
                }
                else camera.transform.SetPositionAndRotation(view.transform.position,view.transform.rotation);
                rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
                camera.targetTexture=rt;
                camera.aspect=(float)w/h;
                camera.Render();
                var result=Read(rt);
                if(chart)
                {
                    Vegetation(result,world.map);
                    Contours(result,world.map);
                    Exits(result,world.map);
                }
                return result;
            }
            finally
            {
                if(chart)world.ApplyLight(world.map.weather);
                world.terrain.treeDistance=trees;
                world.terrain.detailObjectDistance=grass;
                world.terrain.drawTreesAndFoliage=vegetation;
                camera.targetTexture=null;
                RenderTexture.active=previous;
                if(rt) RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(camera.gameObject);
            }
        }

        // Draw only the evacuation symbols, after contours and vegetation, in map coordinates.
        public static void Exits(Picture picture,MapData map)
        {
            int w=picture.width,h=picture.height;
            int r=Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(w,h)*.021f),12,38);
            foreach(var exit in map.objects)
            {
                if(exit.kind!=Kind.Exit) continue;
                int cx=Mathf.RoundToInt(exit.x/map.width*(w-1)),cy=Mathf.RoundToInt(exit.z/map.length*(h-1));
                for(int y=Math.Max(0,cy-r);y<=Math.Min(h-1,cy+r);y++)
                for(int x=Math.Max(0,cx-r);x<=Math.Min(w-1,cx+r);x++)
                {
                    int dx=Math.Abs(x-cx),dy=Math.Abs(y-cy),d=dx*dx+dy*dy;
                    if(d>r*r) continue;
                    bool rim=d>(r-2)*(r-2);
                    bool white=d>r*r*.74f || (Math.Min(dx,dy)<=r*.16f && Math.Max(dx,dy)<=r*.58f);
                    int p=3*(y*w+x);
                    picture.rgb[p]=(byte)(rim?10:white?255:0);
                    picture.rgb[p+1]=(byte)(rim?40:white?255:125);
                    picture.rgb[p+2]=(byte)(rim?32:white?255:58);
                }
            }
        }

        // North-up plan symbols derived exclusively from the saved terrain data.
        static void Vegetation(Picture image,MapData map)
        {
            int w=image.width,h=image.height;
            var rgb=image.rgb;
            void Mix(int p,int r,int g,int b,int opacity)
            {
                rgb[p]=(byte)((rgb[p]*(256-opacity)+r*opacity)>>8);
                rgb[p+1]=(byte)((rgb[p+1]*(256-opacity)+g*opacity)>>8);
                rgb[p+2]=(byte)((rgb[p+2]*(256-opacity)+b*opacity)>>8);
            }
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                int i=x*MapData.D/w,j=y*MapData.D/h,p=(y*w+x)*3;
                int grass=map.details[0][j,i],dry=map.details[1][j,i];
                // Lighten the aerial photograph to keep trails and clearings legible.
                Mix(p,241,232,187,78);
                if(grass>0) Mix(p,154,194,88,grass*6);
                if(dry>0) Mix(p,220,184,83,dry*6);
            }
            float scale=(float)w/map.width;
            foreach(var tree in map.trees)
            {
                int cx=(int)(tree.x*scale),cy=(int)(tree.z*h/map.length);
                float radius=tree.type switch {0=>1.15f,1=>1.8f,2=>2.1f,_=>.8f};
                int r=Mathf.Max(2,Mathf.RoundToInt(radius*tree.scale*scale));
                int tone=(int)tree.angle%23;
                bool bare=tree.type==3;
                for(int y=Math.Max(0,cy-r);y<=Math.Min(h-1,cy+r);y++)
                for(int x=Math.Max(0,cx-r);x<=Math.Min(w-1,cx+r);x++)
                {
                    int dx=x-cx,dy=y-cy,d=dx*dx+dy*dy;
                    if(d>r*r) continue;
                    int light=16*(dy-dx)/r+tone;
                    int p=3*(y*w+x);
                    if(bare) Mix(p,103,87,62,185);
                    else if(d*4>r*r*3) Mix(p,25,66,50,175);
                    else Mix(p,42+light,94+light,56+light,200);
                }
            }
        }

        // Draw a thin contour where adjacent samples cross a 5 m elevation band.
        // Keep broad, flat areas clear even when their height is exactly a multiple of five.
        static void Contours(Picture image,MapData map)
        {
            int w=image.width,h=image.height;
            var above=new int[w];
            for(int y=0;y<h;y++)
            {
                int left=0;
                float v=(y+.5f)*(MapData.H-1)/h;
                int z=(int)v;
                for(int x=0;x<w;x++)
                {
                    float u=(x+.5f)*(MapData.H-1)/w;
                    int i=(int)u;
                    var a=map.heights;
                    float low=a[z,i]+(a[z,i+1]-a[z,i])*(u-i);
                    float high=a[z+1,i]+(a[z+1,i+1]-a[z+1,i])*(u-i);
                    int band=(int)((low+(high-low)*(v-z))*map.ceiling/5+.0001f);
                    if((x>0 && left!=band) || (y>0 && above[x]!=band))
                    {
                        int k=(y*w+x)*3;
                        image.rgb[k]=(byte)((image.rgb[k]+110)/2);
                        image.rgb[k+1]=(byte)((image.rgb[k+1]+56)/2);
                        image.rgb[k+2]=(byte)((image.rgb[k+2]+22)/2);
                    }
                    left=above[x]=band;
                }
            }
        }

        static Picture Read(RenderTexture rt)
        {
            var temp=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=rt;
                temp.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                return new Picture{width=rt.width,height=rt.height,rgb=temp.GetRawTextureData()};
            }
            finally { Object.Destroy(temp); }
        }

        // Bound the source before decoding. Only manually chosen pictures reach this path.
        static (int width,int height) Dimensions(byte[] b)
        {
            int U16(int i)=>b[i]*256+b[i+1];
            if(b.Length>=33 && U16(0)==0x8950 && U16(2)==0x4e47 && U16(12)==0x4948 &&
                U16(14)==0x4452 && U16(16)==0 && U16(20)==0) return (U16(18),U16(22));
            if(b.Length>=16 && U16(0)==0xffd8)
            {
                int i=2;
                while(i+9<b.Length && b[i]==255)
                {
                    int tag=b[i+1],n=U16(i+2);
                    if(tag==192 || tag==194) return (U16(i+7),U16(i+5));
                    if(n<2 || tag==218) break;
                    i+=n+2;
                }
            }
            throw new InvalidDataException("Выберите изображение PNG или JPEG.");
        }
        public static Picture Import(string path,int max)
        {
            using var file=File.OpenRead(path);
            if(file.Length>16777216) throw new InvalidDataException("Изображение больше 16 МБ.");
            using var reader=new BinaryReader(file);
            var bytes=reader.ReadBytes((int)file.Length);
            var (width,height)=Dimensions(bytes);
            if(width<1 || height<1 || width>4096 || height>4096)
                throw new InvalidDataException("Допустимый размер до 4096 × 4096.");
            var t=new Texture2D(2,2);
            var previous=RenderTexture.active;
            RenderTexture rt=null;
            try
            {
                if(!t.LoadImage(bytes,true) || t.width!=width || t.height!=height)
                    throw new InvalidDataException("Ошибка чтения изображения.");
                float s=Mathf.Min(1,max/(float)Math.Max(width,height));
                rt=RenderTexture.GetTemporary(Math.Max(1,Mathf.RoundToInt(width*s)),Math.Max(1,Mathf.RoundToInt(height*s)));
                Graphics.Blit(t,rt);
                return Read(rt);
            }
            finally
            {
                RenderTexture.active=previous;
                if(rt) RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(t);
            }
        }
    }

    internal static class WindowsFiles
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Dialog
        {
            public int size;
            public IntPtr owner,instance,filter,custom;
            public int maxCustom,index;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxTitle;
            public IntPtr directory,title;
            public int flags;
            public short fileOffset,extension;
            public IntPtr suffix,user,hook,template,reserved;
            public int reserved2,flagsEx;
        }
        [DllImport("comdlg32.dll",ExactSpelling=true)] static extern bool GetOpenFileNameW(ref Dialog info);
        [DllImport("comdlg32.dll",ExactSpelling=true)] static extern bool GetSaveFileNameW(ref Dialog info);
        [DllImport("comdlg32.dll")] static extern int CommDlgExtendedError();
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();

        // The VR training must keep rendering while the operator browses folders.
        public static Task<string> ChooseTrack()
        {
            var owner=GetActiveWindow();
            var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                try
                {
                    result.SetResult(Show(owner,true,"Маршрут VR-игрока (*.csv)\0*.csv\0\0",null,"csv","Сохранить маршрут VR-игрока"));
                }
                catch(Exception e) { result.TrySetException(e); }
            }){IsBackground=true,Name="Save player track"};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return result.Task;
        }

        public static string Choose(bool save=false,bool picture=false,string filter=null,string folder=null,string suffix="aitf")
        {
            return Show(GetActiveWindow(),save,filter??(picture?"Изображения\0*.png;*.jpg;*.jpeg\0\0":"Карты леса\0*.aitf\0\0"),folder,suffix);
        }
        static string Show(IntPtr owner,bool save,string filter,string folder,string suffix,string title=null)
        {
            var d=new Dialog{size=Marshal.SizeOf<Dialog>(),owner=owner,index=1,
                flags=0x80000|0x800|8|(save?2:0x1000),maxFile=32768};
            try
            {
                d.file=Marshal.AllocHGlobal(d.maxFile*2);
                if(title!=null)d.title=Marshal.StringToHGlobalUni(title);
                if(folder!=null)d.directory=Marshal.StringToHGlobalUni(folder);
                Marshal.WriteInt16(d.file,0);
                d.filter=Marshal.StringToHGlobalUni(filter);
                if(save) d.suffix=Marshal.StringToHGlobalUni(suffix);
                if(save?GetSaveFileNameW(ref d):GetOpenFileNameW(ref d)) return Marshal.PtrToStringUni(d.file);
                if(CommDlgExtendedError()!=0) throw new IOException("Не удалось открыть диалог Windows.");
                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(d.file);
                Marshal.FreeHGlobal(d.title);
                Marshal.FreeHGlobal(d.directory);
                Marshal.FreeHGlobal(d.filter);
                Marshal.FreeHGlobal(d.suffix);
            }
        }
    }
}
