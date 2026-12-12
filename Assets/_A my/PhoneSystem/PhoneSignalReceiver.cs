using UnityEngine;
using System.Collections.Generic;

namespace Forest.Phone
{
    public sealed class PhoneSignalReceiver : MonoBehaviour
    {
        readonly Dictionary<Collider,SignalZone> zones = new();
        readonly List<Collider> stale = new();
        public int Strength { get; private set; } = 5;
        void OnTriggerEnter(Collider other)
        {
            if (other.isTrigger && other.TryGetComponent<SignalZone>(out var z)) zones[other] = z;
        }
        void OnTriggerExit(Collider other) => zones.Remove(other);
        void OnDisable() { zones.Clear(); Strength = 5; }
        void FixedUpdate()
        {
            SignalZone best = null;
            foreach (var pair in zones)
            {
                var c = pair.Key;
                var z = pair.Value;
                if (!c || !z || !c.enabled || !c.isTrigger || !c.gameObject.activeInHierarchy)
                    stale.Add(c);
                else if (z.isActiveAndEnabled && (!best || z.priority > best.priority ||
                         (z.priority == best.priority && z.strength < best.strength))) best = z;
            }
            foreach (var c in stale) zones.Remove(c);
            stale.Clear();
            Strength = best ? Mathf.Clamp(best.strength,0,5) : 5;
        }
    }
}
