using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Outernet.ExampleLBE
{
    public class ReferenceFrameXRGrabInteractable : XRGrabInteractable
    {
        public Transform referenceFrame;

        protected override void Grab()
        {
            base.Grab();
            transform.SetParent(referenceFrame);
        }
    }
}