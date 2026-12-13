using UnityEngine;
using System;

namespace Forest.Phone
{
    [CreateAssetMenu(menuName="Forest/Качество связи")]
    public sealed class SignalQuality : ScriptableObject
    {
        [Serializable]
        public struct Profile
        {
            [Range(0,1),Tooltip("Вероятность потери фрагмента")] public float loss;
            [Range(10,500),Tooltip("Длина фрагмента, мс")] public int ms;
            [Range(0,1),Tooltip("Коэффициент фильтра низких частот")] public float filter;
            [Range(0,.1f),Tooltip("Амплитуда шума")] public float noise;
            [Range(0,1),Tooltip("Доля цифрового искажения")] public float distortion;
            public Profile(float l,int duration,float f,float n,float d)
            { loss=l; ms=duration; filter=f; noise=n; distortion=d; }
        }
        [Range(1,6),Tooltip("Усиление речи до добавления помех")] public float voiceGain = 3;
        [Tooltip("Индексы от 0 до 5 соответствуют делениям связи")]
        public Profile[] profiles = {
            new(1,100,0,0,0), new(.89f,95,.09f,.0073f,.9f), new(.53f,145,.16f,.0053f,.65f),
            new(.20f,85,.28f,.003f,.35f), new(.035f,35,.53f,.00067f,.08f), new(0,20,1,0,0)
        };
    }

    // One independent stream per direction. No Unity calls on the audio thread.
    public sealed class RadioFilter
    {
        uint state;
        int previous = -1, remaining;
        float low, envelope;
        bool lost;
        public RadioFilter(uint seed) => state = seed;
        float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00ffffff) / 16777216f;
        }
        public float Process(float x, int bars, SignalQuality.Profile p)
        {
            if (bars != previous) { previous = bars; low = envelope = 0; remaining = 0; }
            if (bars == 5) return x;
            if (bars == 0) return 0;
            if (remaining-- <= 0)
            {
                lost = Next() < p.loss;
                remaining = 48 * p.ms - 1;
            }
            envelope += ((lost ? 0 : 1) - envelope) * .03f;
            low += (x - low) * p.filter;
            float crushed = (float)Math.Round(low * 50) / 50;
            return envelope * (low + (crushed-low)*p.distortion) + (2*Next()-1)*p.noise;
        }
    }
}
