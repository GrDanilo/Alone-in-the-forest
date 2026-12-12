using UnityEngine;

namespace Forest.Phone
{
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    public sealed class SignalZone : MonoBehaviour
    {
        [Range(0,5), Tooltip("Число делений сети внутри триггера")] public int strength = 3;
        [Tooltip("Больший приоритет перекрывает меньший")] public int priority;
        void Reset() => GetComponent<Collider>().isTrigger = true;
        void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider>();
            Gizmos.color = Color.Lerp(Color.red, Color.green, strength / 5f);
            if (box)
            {
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawWireCube(box.center, box.size);
                Gizmos.matrix = Matrix4x4.identity;
            }
            else if (TryGetComponent<Collider>(out var c)) Gizmos.DrawWireCube(c.bounds.center,c.bounds.size);
        }
    }
}
