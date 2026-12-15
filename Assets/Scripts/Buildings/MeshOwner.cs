using UnityEngine;

namespace Platuva.Buildings
{
    // Frees a mesh made at runtime (the mound under a building) with the object that shows it
    public class MeshOwner : MonoBehaviour
    {
        public Mesh Mesh;

        void OnDestroy()
        {
            if (Mesh) Destroy(Mesh);
        }
    }
}
