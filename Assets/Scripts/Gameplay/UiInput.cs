using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// What the interface keeps of the mouse and the keyboard for itself, so that the world
    /// behind a panel does not answer too: no zoom when scrolling over a panel, no camera
    /// slide while typing in a field.
    /// </summary>
    public static class UiInput
    {
        static readonly List<VisualElement> roots = new();

        /// <summary>Has a screen's elements counted as interface, for as long as the screen is up.</summary>
        public static void Claim(VisualElement root)
        {
            if (!roots.Contains(root)) roots.Add(root);
        }

        public static void Release(VisualElement root) => roots.Remove(root);

        /// <summary>Whether a point of the screen, in pixels from its bottom left, is over a panel or a button.</summary>
        public static bool IsOver(Vector2 screenPoint)
        {
            foreach (VisualElement root in roots)
            {
                IPanel panel = root.panel;
                if (panel == null) continue;

                // Panels count from the top left.
                Vector2 point = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPoint.x, Screen.height - screenPoint.y));
                if (panel.Pick(point) != null) return true;
            }

            return false;
        }

        /// <summary>Whether the keyboard is writing in a field: its keys are then no shortcuts.</summary>
        public static bool IsTyping
        {
            get
            {
                foreach (VisualElement root in roots)
                {
                    var focused = root.panel?.focusController?.focusedElement as VisualElement;
                    for (VisualElement element = focused; element != null; element = element.parent)
                    {
                        if (element.ClassListContains(TextField.ussClassName) || element.ClassListContains(TextInputBaseField<string>.ussClassName)) return true;
                    }
                }

                return false;
            }
        }
    }
}
