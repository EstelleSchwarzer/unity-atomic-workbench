using System;
using UnityEditor;
using UnityEngine;

namespace AtomicWorkbench.Settings
{
    internal enum HandleVisibilityMode
    {
        AlwaysSubtle = 0,
        HoverOnly = 1,
        AltKeyOnly = 2
    }

    internal static class AtomicWorkbenchSettings
    {
        private const string Prefix = "AtomicWorkbench_";

        public static event Action SettingsChanged;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Prefix + "Enabled", true);
            set { EditorPrefs.SetBool(Prefix + "Enabled", value); Notify(); }
        }

        public static bool IncludeTJunctions
        {
            get => EditorPrefs.GetBool(Prefix + "IncludeTJunctions", true);
            set { EditorPrefs.SetBool(Prefix + "IncludeTJunctions", value); Notify(); }
        }

        public static bool ShowOrb
        {
            get => EditorPrefs.GetBool(Prefix + "ShowOrb", true);
            set { EditorPrefs.SetBool(Prefix + "ShowOrb", value); Notify(); }
        }

        public static HandleVisibilityMode VisibilityMode
        {
            get => (HandleVisibilityMode)EditorPrefs.GetInt(Prefix + "VisibilityMode", (int)HandleVisibilityMode.AlwaysSubtle);
            set { EditorPrefs.SetInt(Prefix + "VisibilityMode", (int)value); Notify(); }
        }

        public static float HandleRadius
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "HandleRadius", 13f), 8f, 24f);
            set { EditorPrefs.SetFloat(Prefix + "HandleRadius", Mathf.Clamp(value, 8f, 24f)); Notify(); }
        }

        public static float IdleOpacity
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "IdleOpacity", 0.38f), 0.05f, 1f);
            set { EditorPrefs.SetFloat(Prefix + "IdleOpacity", Mathf.Clamp(value, 0.05f, 1f)); Notify(); }
        }

        public static float GuideLineLength
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "GuideLineLength", 120f), 32f, 400f);
            set { EditorPrefs.SetFloat(Prefix + "GuideLineLength", Mathf.Clamp(value, 32f, 400f)); Notify(); }
        }

        public static bool MagneticSnap
        {
            get => EditorPrefs.GetBool(Prefix + "MagneticSnap", true);
            set { EditorPrefs.SetBool(Prefix + "MagneticSnap", value); Notify(); }
        }

        public static float SnapThresholdPx
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "SnapThresholdPx", 10f), 2f, 28f);
            set { EditorPrefs.SetFloat(Prefix + "SnapThresholdPx", Mathf.Clamp(value, 2f, 28f)); Notify(); }
        }

        public static bool WireframePreviewByDefault
        {
            get => EditorPrefs.GetBool(Prefix + "WireframePreview", false);
            set { EditorPrefs.SetBool(Prefix + "WireframePreview", value); Notify(); }
        }

        public static bool DoubleClickFocusMode
        {
            get => EditorPrefs.GetBool(Prefix + "DoubleClickFocus", true);
            set { EditorPrefs.SetBool(Prefix + "DoubleClickFocus", value); Notify(); }
        }

        public static float FocusRatio
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "FocusRatio", 0.78f), 0.62f, 0.88f);
            set { EditorPrefs.SetFloat(Prefix + "FocusRatio", Mathf.Clamp(value, 0.62f, 0.88f)); Notify(); }
        }

        public static float AnimationDuration
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(Prefix + "AnimDuration", 0.18f), 0f, 0.45f);
            set { EditorPrefs.SetFloat(Prefix + "AnimDuration", Mathf.Clamp(value, 0f, 0.45f)); Notify(); }
        }

        public static bool ShowGuidesWhileDragging
        {
            get => EditorPrefs.GetBool(Prefix + "ShowGuides", true);
            set { EditorPrefs.SetBool(Prefix + "ShowGuides", value); Notify(); }
        }

        public static void ResetToDefaults()
        {
            EditorPrefs.DeleteKey(Prefix + "Enabled");
            EditorPrefs.DeleteKey(Prefix + "IncludeTJunctions");
            EditorPrefs.DeleteKey(Prefix + "ShowOrb");
            EditorPrefs.DeleteKey(Prefix + "VisibilityMode");
            EditorPrefs.DeleteKey(Prefix + "HandleRadius");
            EditorPrefs.DeleteKey(Prefix + "IdleOpacity");
            EditorPrefs.DeleteKey(Prefix + "GuideLineLength");
            EditorPrefs.DeleteKey(Prefix + "MagneticSnap");
            EditorPrefs.DeleteKey(Prefix + "SnapThresholdPx");
            EditorPrefs.DeleteKey(Prefix + "WireframePreview");
            EditorPrefs.DeleteKey(Prefix + "DoubleClickFocus");
            EditorPrefs.DeleteKey(Prefix + "FocusRatio");
            EditorPrefs.DeleteKey(Prefix + "AnimDuration");
            EditorPrefs.DeleteKey(Prefix + "ShowGuides");
            Notify();
        }

        private static void Notify()
        {
            SettingsChanged?.Invoke();
        }
    }
}
