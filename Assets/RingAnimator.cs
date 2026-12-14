using UnityEngine;

namespace Outernet.LBEToolkit.Example
{
    public class RingAnimator : MonoBehaviour
    {
        public Vector3 rotationAxis;
        public float rotateSpeed;

        private void Update()
        {
            if (!ExampleLBE.State?.connectedToRoom.value ?? true)
                return;

            transform.localRotation = Quaternion.AngleAxis((float)(ExampleLBE.State.roomTime.value * rotateSpeed % float.MaxValue), rotationAxis);
        }
    }
}