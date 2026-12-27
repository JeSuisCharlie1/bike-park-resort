using UnityEngine;
using UnityEngine.InputSystem;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Makes another mountain with the same settings when R is pressed. Whatever was built
    /// on the previous one is lost. It stands in for the new-game screen until there is one.
    /// </summary>
    public sealed class MountainRoller : MonoBehaviour
    {
        [SerializeField] Mountain mountain;

        InputAction rollAction;

        void Awake()
        {
            rollAction = new InputAction("New Mountain", InputActionType.Button, "<Keyboard>/r");
        }

        void OnEnable() => rollAction.Enable();

        void OnDisable() => rollAction.Disable();

        void OnDestroy() => rollAction.Dispose();

        void Update()
        {
            if (rollAction.WasPressedThisFrame()) mountain.Roll();
        }
    }
}
