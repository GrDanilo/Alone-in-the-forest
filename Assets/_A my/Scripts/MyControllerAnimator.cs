using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

namespace UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets
{
    /// <summary>
    /// Component which reads input values and drives the thumbstick, trigger, and grip transforms
    /// to animate a controller model.
    /// </summary>
    public class MyControllerAnimator : MonoBehaviour
    {
        [SerializeField] private XRInputValueReader<float> m_TriggerInput = new XRInputValueReader<float>("Trigger");
        [SerializeField] private XRInputValueReader<float> m_GripInput = new XRInputValueReader<float>("Grip");
        [SerializeField] private Animator anim;

        void OnEnable()
        {
            m_TriggerInput?.EnableDirectActionIfModeUsed();
            m_GripInput?.EnableDirectActionIfModeUsed();
        }

        void OnDisable()
        {
            m_TriggerInput?.DisableDirectActionIfModeUsed();
            m_GripInput?.DisableDirectActionIfModeUsed();
        }

        void Update()
        {
            if (m_TriggerInput != null)
            {
                var triggerVal = m_TriggerInput.ReadValue();
                anim.SetFloat("Grip", triggerVal);
            }

            if (m_GripInput != null)
            {
                var gripVal = m_GripInput.ReadValue();
                anim.SetFloat("Trigger", gripVal);
            }
        }
    }
}
