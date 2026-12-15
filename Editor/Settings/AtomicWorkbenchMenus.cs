using System.Collections.Generic;
using AtomicWorkbench.Core;
using AtomicWorkbench.UI;
using UnityEditor;
using UnityEngine;

namespace AtomicWorkbench.Settings
{
    internal static class AtomicWorkbenchMenus
    {
        private const string MenuRoot = "Tools/Atomic Workbench/";

        [MenuItem(MenuRoot + "Enabled", false, 0)]
        private static void ToggleEnabled()
        {
            AtomicWorkbenchSettings.Enabled = !AtomicWorkbenchSettings.Enabled;
        }

        [MenuItem(MenuRoot + "Enabled", true, 0)]
        private static bool ToggleEnabledValidate()
        {
            Menu.SetChecked(MenuRoot + "Enabled", AtomicWorkbenchSettings.Enabled);
            return true;
        }

        [MenuItem(MenuRoot + "Show Crosshair Orb", false, 1)]
        private static void ToggleShowOrb()
        {
            AtomicWorkbenchSettings.ShowOrb = !AtomicWorkbenchSettings.ShowOrb;
        }

        [MenuItem(MenuRoot + "Show Crosshair Orb", true, 1)]
        private static bool ToggleShowOrbValidate()
        {
            Menu.SetChecked(MenuRoot + "Show Crosshair Orb", AtomicWorkbenchSettings.ShowOrb);
            return true;
        }

        [MenuItem(MenuRoot + "Refresh Intersections", false, 20)]
        private static void RefreshNow()
        {
            AtomicWorkbenchOverlay.ForceRebuild();
            Debug.Log($"[Atomic Workbench] Detected {AtomicWorkbenchOverlay.DetectedIntersectionCount} intersection handle(s).");
        }

        [MenuItem(MenuRoot + "Preferences...", false, 40)]
        private static void OpenPreferences()
        {
            SettingsService.OpenUserPreferences("Preferences/Atomic Workbench");
        }

        [SettingsProvider]
        public static SettingsProvider CreatePreferencesProvider()
        {
            var provider = new SettingsProvider("Preferences/Atomic Workbench", SettingsScope.User)
            {
                label = "Atomic Workbench",
                keywords = new HashSet<string>(new[]
                {
                    "Atomic", "Workbench", "Split", "4-way", "Cross", "Resize", "Focus", "Layout", "Snap"
                }),
                guiHandler = _ => DrawPreferencesGUI()
            };
            return provider;
        }

        private static void DrawPreferencesGUI()
        {
            EditorGUILayout.Space(6f);

            if (!UnityLayoutBridge.IsValid)
            {
                EditorGUILayout.HelpBox(
                    "Atomic Workbench could not bind Unity internal layout APIs: " + UnityLayoutBridge.InitError,
                    MessageType.Error);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    $"Active — {AtomicWorkbenchOverlay.DetectedIntersectionCount} intersection handle(s) detected.\n" +
                    "• Drag center orb: Simultaneous 4-way / 3-way resize\n" +
                    "• Double-click orb quadrant: Toggle Focus Mode (expand pane ~78%)\n" +
                    "• Hold Shift while dragging: Toggle Wireframe Preview (smooth in heavy scenes)\n" +
                    "• Hold Ctrl/Cmd while dragging: Temporarily disable magnetic snap\n" +
                    "• Right-click orb: Rotate 4 panes, Swap, Center 50×50",
                    MessageType.Info);
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("General", EditorStyles.boldLabel);

            AtomicWorkbenchSettings.Enabled = EditorGUILayout.Toggle("Enable Atomic Workbench", AtomicWorkbenchSettings.Enabled);
            AtomicWorkbenchSettings.IncludeTJunctions = EditorGUILayout.Toggle(
                new GUIContent("Include 3-Way T-Junctions", "Also place handles where 3 panes meet in a T shape."),
                AtomicWorkbenchSettings.IncludeTJunctions);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Handle Appearance", EditorStyles.boldLabel);

            AtomicWorkbenchSettings.ShowOrb = EditorGUILayout.Toggle(
                new GUIContent("Show Crosshair Orb", "Show or hide the circular crosshair orb at all times (including while dragging). The invisible hit-zone remains active."),
                AtomicWorkbenchSettings.ShowOrb);

            using (new EditorGUI.DisabledScope(!AtomicWorkbenchSettings.ShowOrb))
            {
                AtomicWorkbenchSettings.VisibilityMode = (HandleVisibilityMode)EditorGUILayout.EnumPopup(
                    new GUIContent("Visibility Mode", "AlwaysSubtle shows a translucent dot; HoverOnly appears when hovering; AltKeyOnly appears while holding Alt."),
                    AtomicWorkbenchSettings.VisibilityMode);

                AtomicWorkbenchSettings.IdleOpacity = EditorGUILayout.Slider("Idle Opacity", AtomicWorkbenchSettings.IdleOpacity, 0.05f, 1f);
            }

            AtomicWorkbenchSettings.HandleRadius = EditorGUILayout.Slider("Hit / Orb Radius (px)", AtomicWorkbenchSettings.HandleRadius, 8f, 24f);
            AtomicWorkbenchSettings.ShowGuidesWhileDragging = EditorGUILayout.Toggle("Show Hairline Guide While Dragging", AtomicWorkbenchSettings.ShowGuidesWhileDragging);
            using (new EditorGUI.DisabledScope(!AtomicWorkbenchSettings.ShowGuidesWhileDragging))
            {
                AtomicWorkbenchSettings.GuideLineLength = EditorGUILayout.Slider("Guide Hairline Length (px)", AtomicWorkbenchSettings.GuideLineLength, 32f, 400f);
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Dragging & Snapping", EditorStyles.boldLabel);

            AtomicWorkbenchSettings.MagneticSnap = EditorGUILayout.Toggle(
                new GUIContent("Magnetic Ratio Snap", "Snap to 25%, 33%, 50%, 66%, 75% ratios while dragging."),
                AtomicWorkbenchSettings.MagneticSnap);

            using (new EditorGUI.DisabledScope(!AtomicWorkbenchSettings.MagneticSnap))
            {
                AtomicWorkbenchSettings.SnapThresholdPx = EditorGUILayout.Slider("Snap Threshold (px)", AtomicWorkbenchSettings.SnapThresholdPx, 2f, 28f);
            }

            AtomicWorkbenchSettings.WireframePreviewByDefault = EditorGUILayout.Toggle(
                new GUIContent("Wireframe Preview by Default", "Only draw glowing guide lines during drag and apply layout on release. Hold Shift during drag to invert."),
                AtomicWorkbenchSettings.WireframePreviewByDefault);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Focus Mode", EditorStyles.boldLabel);

            AtomicWorkbenchSettings.DoubleClickFocusMode = EditorGUILayout.Toggle("Double-Click Orb for Focus Mode", AtomicWorkbenchSettings.DoubleClickFocusMode);
            using (new EditorGUI.DisabledScope(!AtomicWorkbenchSettings.DoubleClickFocusMode))
            {
                AtomicWorkbenchSettings.FocusRatio = EditorGUILayout.Slider("Focused Pane Ratio", AtomicWorkbenchSettings.FocusRatio, 0.62f, 0.88f);
                AtomicWorkbenchSettings.AnimationDuration = EditorGUILayout.Slider("Animation Duration (s)", AtomicWorkbenchSettings.AnimationDuration, 0f, 0.45f);
            }

            EditorGUILayout.Space(12f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Refresh Handles Now", GUILayout.Height(26f)))
                {
                    AtomicWorkbenchOverlay.ForceRebuild();
                }

                if (GUILayout.Button("Reset Defaults", GUILayout.Height(26f)))
                {
                    AtomicWorkbenchSettings.ResetToDefaults();
                }
            }
        }
    }
}
