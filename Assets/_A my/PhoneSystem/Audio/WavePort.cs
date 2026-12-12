using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Forest.Phone
{
    // Windows shared-mode PCM, 10 ms blocks. The driver owns each header until WHDR_DONE.
    internal sealed class WavePort : IDisposable
    {
        const string Lib = "winmm.dll";
        [StructLayout(LayoutKind.Sequential, Pack=2)]
        struct Format
        {
            public ushort tag, channels;
            public uint rate, bytesPerSecond;
            public ushort align, bits, extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr data;
            public uint length, recorded;
            public IntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }
        [DllImport(Lib)] static extern uint waveInGetNumDevs();
        [DllImport(Lib)] static extern uint waveOutGetNumDevs();
        [DllImport(Lib)] static extern uint waveInGetDevCapsW(UIntPtr id, IntPtr caps, uint size);
        [DllImport(Lib)] static extern uint waveOutGetDevCapsW(UIntPtr id, IntPtr caps, uint size);
        [DllImport(Lib)] static extern uint waveInOpen(out IntPtr h,uint id,ref Format f,IntPtr cb,IntPtr data,uint flags);
        [DllImport(Lib)] static extern uint waveOutOpen(out IntPtr h,uint id,ref Format f,IntPtr cb,IntPtr data,uint flags);
        [DllImport(Lib)] static extern uint waveInPrepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveOutPrepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveInUnprepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveOutUnprepareHeader(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveInAddBuffer(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveOutWrite(IntPtr h,IntPtr p,uint size);
        [DllImport(Lib)] static extern uint waveInStart(IntPtr h);
        [DllImport(Lib)] static extern uint waveInReset(IntPtr h);
        [DllImport(Lib)] static extern uint waveOutReset(IntPtr h);
        [DllImport(Lib)] static extern uint waveInClose(IntPtr h);
        [DllImport(Lib)] static extern uint waveOutClose(IntPtr h);

        public static string[] Names(bool input)
        {
            var names = new List<string>();
            IntPtr mem = Marshal.AllocHGlobal(84);
            try
            {
                uint count = input ? waveInGetNumDevs() : waveOutGetNumDevs();
                for(uint i=0;i<count;i++)
                {
                    uint code = input ? waveInGetDevCapsW((UIntPtr)i,mem,80) : waveOutGetDevCapsW((UIntPtr)i,mem,84);
                    string name = code == 0 ? Marshal.PtrToStringUni(IntPtr.Add(mem,8)) : "Недоступно";
                    string key = name;
                    for(int n=2;names.Contains(key);n++) key = name + " #" + n;
                    names.Add(key);
                }
                return names.ToArray();
            }
            finally { Marshal.FreeHGlobal(mem); }
        }

        public const int Frames = 480;
        static readonly uint Size = (uint)Marshal.SizeOf<Header>();
        static readonly int Flags = (int)Marshal.OffsetOf<Header>(nameof(Header.flags));
        readonly IntPtr[] headers;
        readonly GCHandle[] pins;
        readonly short[][] samples;
        readonly bool input;
        IntPtr handle;
        int cursor, prepared;
        static void Check(uint code)
        {
            if(code != 0) throw new InvalidOperationException("Ошибка аудиоустройства Windows ("+code+")");
        }
        public WavePort(bool capture, int device)
        {
            input = capture;
            int n = input ? 6 : 3;
            headers = new IntPtr[n];
            pins = new GCHandle[n];
            samples = new short[n][];
            ushort channels = (ushort)(input ? 1 : 2);
            var f = new Format { tag=1, channels=channels, rate=48000, align=(ushort)(2*channels),
                bytesPerSecond=(uint)(96000*channels), bits=16 };
            Check(input ? waveInOpen(out handle,(uint)device,ref f,IntPtr.Zero,IntPtr.Zero,0)
                        : waveOutOpen(out handle,(uint)device,ref f,IntPtr.Zero,IntPtr.Zero,0));
            try
            {
                for(int i=0;i<n;i++)
                {
                    samples[i] = new short[Frames*channels];
                    pins[i] = GCHandle.Alloc(samples[i],GCHandleType.Pinned);
                    var h = new Header {data=pins[i].AddrOfPinnedObject(),length=(uint)(samples[i].Length*2)};
                    var ptr = headers[i] = Marshal.AllocHGlobal((int)Size);
                    Marshal.StructureToPtr(h,ptr,false);
                    Check(input ? waveInPrepareHeader(handle,ptr,Size) : waveOutPrepareHeader(handle,ptr,Size));
                    prepared++;
                    Submit();
                }
                if(input) Check(waveInStart(handle));
            }
            catch { Dispose(); throw; }
        }
        public short[] Ready => (Marshal.ReadInt32(headers[cursor],Flags)&1)!=0 ? samples[cursor] : null;
        public void Submit()
        {
            var ptr = headers[cursor];
            Check(input ? waveInAddBuffer(handle,ptr,Size) : waveOutWrite(handle,ptr,Size));
            cursor = (cursor+1)%headers.Length;
        }
        public void Dispose()
        {
            if(handle==IntPtr.Zero) return;
            if(input) waveInReset(handle); else waveOutReset(handle);
            for(int i=0;i<headers.Length;i++)
            {
                var ptr = headers[i];
                if(i<prepared)
                {
                    uint code = input ? waveInUnprepareHeader(handle,ptr,Size) : waveOutUnprepareHeader(handle,ptr,Size);
                    if(code!=0) continue; // Never free a buffer still held by a driver.
                }
                if(pins[i].IsAllocated) pins[i].Free();
                Marshal.FreeHGlobal(ptr);
            }
            if(input) waveInClose(handle); else waveOutClose(handle);
            handle=IntPtr.Zero;
        }
    }
}
