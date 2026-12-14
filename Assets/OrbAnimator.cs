
using UnityEngine;

namespace Outernet.LBEToolkit.Example
{
    public class OrbAnimator : MonoBehaviour
    {
        public float xRotateSpeed;
        public float yRotateSpeed;
        public float zRotateSpeed;

        private void Update()
        {
            if (!ExampleLBE.State?.connectedToRoom.value ?? true)
                return;

            transform.localRotation = Quaternion.Euler(
                (float)(ExampleLBE.State.roomTime.value * xRotateSpeed % float.MaxValue),
                (float)(ExampleLBE.State.roomTime.value * yRotateSpeed % float.MaxValue),
                (float)(ExampleLBE.State.roomTime.value * zRotateSpeed % float.MaxValue)
            );
        }
    }
}