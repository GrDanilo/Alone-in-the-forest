using System;
using System.Numerics;

namespace Forest.Phone
{
    // One instance per microphone. 48 kHz mono, 10 ms hop and 50% overlap.
    public sealed class VoiceProcessor
    {
        const int Hop = 480, Size = 1024;
        readonly Complex[] spectrum = new Complex[Size];
        readonly Complex[] roots = new Complex[Size/2];
        readonly double[] window = new double[Hop*2];
        readonly double[] previous = new double[Hop], tail = new double[Hop];
        readonly double[] noise = new double[Size/2+1], power = new double[Size/2+1];
        readonly int[] reversed = new int[Size];
        double gate, floor;
        int hold;

        public VoiceProcessor()
        {
            for(int i=0;i<Size/2;i++) roots[i]=Complex.FromPolarCoordinates(1,-2*Math.PI*i/Size);
            for(int i=0;i<window.Length;i++) window[i]=Math.Sin(Math.PI*(i+.5)/window.Length);
            for(int i=1;i<Size;i++) reversed[i]=(reversed[i>>1]>>1)|((i&1)*(Size/2));
            Reset();
        }

        public void Reset()
        {
            Array.Clear(previous,0,Hop);
            Array.Clear(tail,0,Hop);
            Array.Clear(power,0,power.Length);
            Array.Fill(noise,.00048);
            gate=0;
            floor=.001;
            hold=0;
        }

        void Transform(bool inverse)
        {
            for(int i=0;i<Size;i++)
            {
                int j=reversed[i];
                if(i<j) (spectrum[i],spectrum[j])=(spectrum[j],spectrum[i]);
            }
            for(int width=2;width<=Size;width*=2)
            {
                int half=width/2;
                for(int start=0;start<Size;start+=width)
                for(int j=0;j<half;j++)
                {
                    var w=roots[j*(Size/width)];
                    var odd=spectrum[start+j+half]*(inverse?Complex.Conjugate(w):w);
                    var even=spectrum[start+j];
                    spectrum[start+j]=even+odd;
                    spectrum[start+j+half]=even-odd;
                }
            }
        }

        public void Process(short[] input, float[] output, float gain)
        {
            double energy=0;
            for(int i=0;i<Hop;i++)
            {
                double x=input[i]/32768d;
                energy+=x*x;
                spectrum[i]=previous[i]*window[i];
                spectrum[Hop+i]=x*window[Hop+i];
                previous[i]=x;
            }
            Array.Clear(spectrum,Hop*2,Size-Hop*2);
            Transform(false);

            // Estimate the background mainly during pauses. Keep consonants and word endings.
            double rms=Math.Sqrt(energy/Hop);
            // A steady broadband input may already exceed the initial noise estimate.
            // Exclude the dominant harmonics of voiced sounds from noise learning.
            double total=0, strongest=0;
            for(int i=3;i<175;i++)
            {
                var b=spectrum[i];
                double p=b.Real*b.Real+b.Imaginary*b.Imaginary;
                total+=p;
                strongest=Math.Max(p,strongest);
            }
            bool broadband=strongest<total*.065 && rms<.025;
            // A 50/60 Hz hum can exceed the gate threshold without containing speech.
            bool rumble=total<energy*5;
            bool quiet=rumble || rms<.0016 || broadband ||
                (rms<Math.Min(.012,1.8*floor) && strongest<total*.16);
            if(quiet) floor+=.08*(rms-floor);
            if(!quiet) hold=16;
            else if(hold>0) hold--;
            for(int i=0;i<=Size/2;i++)
            {
                var bin=spectrum[i];
                double p=bin.Real*bin.Real+bin.Imaginary*bin.Imaginary;
                power[i]+=.45*(p-power[i]);
                double rate=quiet && hold==0 ? .12 : power[i]<noise[i] ? .04 : .00015;
                noise[i]+=rate*(power[i]-noise[i]);
                // Reject rumble and hiss. Suppress stationary bins even while speech is present.
                double band=Math.Min(1,Math.Max(0,(i-1)*.5))*Math.Clamp((202-i)/32d,0,1);
                double weight=band*Math.Clamp(1-1.6*noise[i]/(Math.Max(p,power[i])+1e-12),.06,1);
                spectrum[i]*=weight;
                if(i>0 && i<Size/2) spectrum[Size-i]=Complex.Conjugate(spectrum[i]);
            }
            Transform(true);
            for(int i=0;i<Hop;i++)
            {
                gate+=hold>0?(1-gate)*.035:-gate*.003;
                double x=(tail[i]+spectrum[i].Real*window[i]/Size)*gate*gain;
                tail[i]=spectrum[i+Hop].Real*window[i+Hop]/Size;
                // Linear gain on normal speech, soft peak limiting on loud syllables.
                if(Math.Abs(x)>.75) x=Math.Sign(x)*(.75+.23*Math.Tanh((Math.Abs(x)-.75)/.23));
                output[i]=(float)x;
            }
        }
    }
}
