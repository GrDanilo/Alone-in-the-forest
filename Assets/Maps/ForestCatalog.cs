using System.Linq;
using UnityEngine;

namespace Forest.Maps
{
    public sealed class ForestCatalog : ScriptableObject
    {
        public TerrainLayer ground;
        public Texture2D[] soils;
        public Texture2D grass, forest;
        public GameObject[] trees;
        public GameObject rig;
        public Material terrain, wall, overlay;

        public static ForestCatalog Load()
        {
            var c = Resources.Load<ForestCatalog>("ForestCatalog");
            if (!c || !c.ground || !c.ground.diffuseTexture || !c.grass || !c.forest ||
                !c.rig || !c.terrain || !c.wall || !c.overlay || c.soils.Length != 3 ||
                c.soils.Any(t => !t) || c.trees.Length != 4 ||
                c.trees.Any(t => !t || !t.GetComponentInChildren<Collider>()))
                throw new System.IO.InvalidDataException("Каталог леса повреждён или неполон.");
            return c;
        }
    }
}
