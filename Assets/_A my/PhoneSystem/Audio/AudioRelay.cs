using System;
using System.Threading;
using UnityEngine;

namespace Forest.Phone
{
    // One writer, one reader. A full queue drops input instead of growing latency.
    internal sealed class StreamQueue
    {
        readonly float[] data = new float[8192];
        volatile int read, write;
        public int Count => (write-read)&8191;
        public void Push(float value)
        {
            int next = (write+1)&8191;
            if(next == read) return;
            data[write] = value;
            write = next;
        }
        public void PushStereo(float left,float right)
        {
            int second=(write+1)&8191;
            int next=(write+2)&8191;
            int pos=read;
            if(second==pos || next==pos) return;
            data[write]=left;
            data[second]=right;
            write=next;
        }
        public void Clear() => read=write;
        public float Pop()
        {
            if(read == write) return 0;
            float x = data[read];
            read = (read+1)&8191;
            return x;
        }
    }

    internal enum Sound { Silent, Calling, Ring, End, Lost, Test }
    internal sealed class AudioRelay : IDisposable
    {
        public volatile float pcLevel, vrLevel, pcVolume, vrVolume, toPC, toVR, pan;
        public volatile int bars = 5;
        public volatile bool talk, monitor;
        public volatile string error;
        public volatile Sound pcSound, vrSound;
        public readonly StreamQueue forest = new();
        readonly int[] ids;
        readonly SignalQuality.Profile[] profiles;
        readonly float voiceGain;
        readonly Thread worker;
        volatile bool stop;
        public AudioRelay(int[] devices, SignalQuality quality, float pc, float vr)
        {
            ids = (int[])devices.Clone();
            profiles = (SignalQuality.Profile[])quality.profiles.Clone();
            voiceGain=quality.voiceGain;
            pcVolume=pc; vrVolume=vr;
            worker = new Thread(Pump) { IsBackground=true, Name="Forest audio" };
            worker.Start();
        }
        public void Dispose() { stop = true; worker.Join(); }

        sealed class Channel : IDisposable
        {
            readonly int index;
            readonly WavePort output;
            WavePort mic;
            readonly RadioFilter filter;
            readonly StreamQueue voice = new();
            readonly VoiceProcessor processor = new();
            readonly float[] clean = new float[WavePort.Frames];
            bool playing, sending;
            float fade;
            int lastSignal;
            Sound current;
            int tick;
            public float level;
            public Channel(int input, int sink, uint seed)
            {
                index=input;
                output=new WavePort(false,sink);
                filter=new RadioFilter(seed);
            }
            public void Dispose() { mic?.Dispose(); output.Dispose(); }
            public void Capture(bool active, bool send, int signal, SignalQuality.Profile profile, float boost)
            {
                if(sending && (!send || (signal==5 && lastSignal!=5)))
                {
                    if(!send) processor.Reset();
                    voice.Clear();
                    playing=false;
                    fade=0;
                }
                sending=send;
                lastSignal=signal;
                if(!active)
                {
                    if(mic!=null) { mic.Dispose(); mic=null; level=0; }
                    return;
                }
                mic ??= new WavePort(true,index);
                for(int n=0;n<6;n++)
                {
                    var src=mic.Ready;
                    if(src==null) break;
                    float peak=0;
                    foreach(short sample in src)
                    {
                        float x=sample/32768f;
                        peak=Math.Max(peak,Math.Abs(x));
                    }
                    if(send)
                    {
                        processor.Process(src,clean,boost);
                        foreach(float x in clean) voice.Push(filter.Process(x,signal,profile));
                    }
                    level=Math.Max(peak,level*.91f);
                    mic.Submit();
                }
            }
            float Tone(Sound sound)
            {
                if(current!=sound) { current=sound; tick=0; }
                if(sound==Sound.Silent) return 0;
                int t=tick++;
                int period=sound==Sound.Ring ? 96000 : 192000;
                if(sound==Sound.Ring || sound==Sound.Calling) t%=period;
                int duration=sound switch { Sound.Ring=>36000, Sound.Calling=>48000,
                    Sound.Test=>22000, Sound.Lost=>21000, _=>9000 };
                if(t>=duration) return 0;
                float hz=sound switch { Sound.Ring=>t%16000<8000?660:880, Sound.Lost=>310,
                    Sound.Test=>550, _=>425 };
                float fade=Math.Min(1, Math.Min(t,duration-t)/240f);
                return .13f*fade*(float)Math.Sin(2*Math.PI*hz*t/48000);
            }
            static short Pcm(float x) => (short)(Math.Clamp(x,-1,1)*32767);
            public void Play(bool connected,float gain,float balance,float volume,Sound sound,StreamQueue environment)
            {
                for(int n=0;n<3;n++)
                {
                    var dst=output.Ready;
                    if(dst==null) break;
                    // Reserve one frame for jitter between the two independent device clocks.
                    if(!playing && voice.Count>=2*WavePort.Frames) playing=true;
                    bool draining=playing && voice.Count<=WavePort.Frames;
                    for(int i=0;i<dst.Length;i+=2)
                    {
                        float v=playing?voice.Pop():0;
                        if(playing)
                            fade=draining && i>=dst.Length-128 ? Math.Max(0,fade-1f/64) : Math.Min(1,fade+1f/64);
                        v*=fade;
                        float mono=(connected?v*gain:0)+Tone(sound);
                        dst[i]=Pcm(volume*(mono*(1-Math.Max(0,balance))+(environment?.Pop()??0)));
                        dst[i+1]=Pcm(volume*(mono*(1+Math.Min(0,balance))+(environment?.Pop()??0)));
                    }
                    if(draining) playing=false;
                    output.Submit();
                }
            }
        }
        void Pump()
        {
            try
            {
                // Capture and output at opposite ends of each telephone channel.
                using var downstream=new Channel(ids[0],ids[3],413);
                using var upstream=new Channel(ids[2],ids[1],671);
                while(!stop)
                {
                    int signal=bars;
                    bool send=talk && signal>0;
                    downstream.Capture(send||monitor,send,signal,profiles[signal],voiceGain);
                    upstream.Capture(send||monitor,send,signal,profiles[signal],voiceGain);
                    pcLevel=downstream.level;
                    vrLevel=upstream.level;
                    downstream.Play(send,toVR,pan,vrVolume,vrSound,forest);
                    upstream.Play(send,toPC,0,pcVolume,pcSound,null);
                    Thread.Sleep(2);
                }
            }
            catch(Exception e) { error=e.Message; }
        }
    }
}
