using UnityEngine;

namespace Forest.Phone
{
    public sealed class PhoneBattery : MonoBehaviour
    {
        [Range(0,100), Tooltip("Начальный заряд, %")] public float initial = 100;
        [Min(0), Tooltip("Расход за минуту разговора, %")] public float callRate = 1;
        [Min(0), Tooltip("Расход фонарика за минуту, %")] public float lightRate = 1;
        public double Charge { get; private set; }
        void Awake() => Charge = initial;
        internal void SetInitialCharge(int percent)
        {
            initial=Mathf.Clamp(percent,0,100);
            Charge=initial;
        }
        public void Drain(double seconds, bool talking, bool light)
        {
            Charge = System.Math.Max(0, Charge - seconds *
                ((talking ? callRate : 0) + (light ? lightRate : 0)) / 60d);
        }
    }
}
