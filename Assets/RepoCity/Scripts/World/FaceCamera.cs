using UnityEngine;

namespace RepoCity
{
    /// <summary>Keeps a floating label turned toward the camera, so it reads from any side.</summary>
    public class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
