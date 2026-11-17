using UnityEngine;
using UnityEngine.EventSystems;
#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace FishPunch.Samples
{
    /// <summary>
    /// Sits on a sample's panel canvas and gives the scene's EventSystem the input module for the input handling the project uses.
    /// </summary>
    /// <remarks>
    /// The legacy module throws in a project set to the Input System only, and the Input System's module does not exist without that
    /// package, so the sample scenes ship their EventSystem without a module and this adds the one that fits.
    /// </remarks>
    [DisallowMultipleComponent]
    public class SampleCanvas : MonoBehaviour
    {
        private void Awake() => EnsureInputModule();

        /// <summary>
        /// Adds the input module that matches the project's input handling, unless the scene's EventSystem already has one.
        /// </summary>
        public static void EnsureInputModule()
        {
            EventSystem eventSystem = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();

            if (eventSystem == null || eventSystem.GetComponent<BaseInputModule>() != null)
                return;

#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
#else
            eventSystem.gameObject.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
