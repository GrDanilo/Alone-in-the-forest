using UnityEngine;
namespace Forest.Maps
{
    // Append only: the order of the built-in entries is part of the map format.
    public sealed class SceneryCatalog : ScriptableObject
    {
        public Material[] skies;
        public Material panorama,water,model;
        public GameObject[] props;
        public AudioClip[] sounds;
        public AudioClip click,confirm,hover;
        public static SceneryCatalog Load()=>Resources.Load<SceneryCatalog>("SceneryCatalog");
    }
}
