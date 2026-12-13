using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Forest.Phone
{
    public sealed class PhoneGrab : XRGrabInteractable
    {
        [Tooltip("Хват левой рукой")] public Transform leftGrip;
        [Tooltip("Хват правой рукой")] public Transform rightGrip;
        Renderer hiddenHand;
        bool wasHidden;
        IXRSelectInteractor owner;
        GameObject posedHand;

        Transform Grip(IXRInteractor interactor) => interactor?.handedness switch
        {
            InteractorHandedness.Left => leftGrip,
            InteractorHandedness.Right => rightGrip,
            _ => null
        };

        public override Transform GetAttachTransform(IXRInteractor interactor)
        {
            var grip=Grip(interactor);
            return grip ? grip : base.GetAttachTransform(interactor);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            RestoreHand();
            var grip=Grip(args.interactorObject);
            var controller=args.interactorObject.transform.parent;
            var hand=controller ? controller.Find("WhiteHand") : null;
            if(grip && hand && grip.childCount>0)
            {
                hiddenHand=hand.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if(hiddenHand)
                {
                    owner=args.interactorObject;
                    wasHidden=hiddenHand.forceRenderingOff;
                    hiddenHand.forceRenderingOff=true;
                    posedHand=grip.GetChild(0).gameObject;
                    posedHand.SetActive(true);
                }
            }
            base.OnSelectEntered(args);
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            if(owner==args.interactorObject) RestoreHand();
            base.OnSelectExited(args);
        }

        protected override void OnDisable()
        {
            RestoreHand();
            base.OnDisable();
        }

        void RestoreHand()
        {
            if(hiddenHand) hiddenHand.forceRenderingOff=wasHidden;
            if(posedHand) posedHand.SetActive(false);
            hiddenHand=null;
            posedHand=null;
            owner=null;
        }
    }
}
