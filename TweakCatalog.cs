using System.Collections.Generic;

namespace ProgramsHub
{
    public sealed class TweakDefinition
    {
        public TweakDefinition(
            string name, string description, string resourceName,
            bool requiresAdministrator, string restoreResourceName = null)
        {
            Name = name;
            Description = description;
            ResourceName = resourceName;
            RequiresAdministrator = requiresAdministrator;
            RestoreResourceName = restoreResourceName;
        }

        public string Name { get; private set; }
        public string Description { get; private set; }
        public string ResourceName { get; private set; }
        public bool RequiresAdministrator { get; private set; }
        public string RestoreResourceName { get; private set; }
        public bool HasRestoreAction
        {
            get { return !string.IsNullOrWhiteSpace(RestoreResourceName); }
        }
        public string PermissionText
        {
            get { return RequiresAdministrator ? "Administrator access required" : "Current-user settings"; }
        }
    }

    public static class TweakCatalog
    {
        public static IList<TweakDefinition> CreateItems()
        {
            return new List<TweakDefinition>
            {
                new TweakDefinition(
                    "Windows Debloat",
                    "Removes the listed built-in apps and components, attempts to uninstall Microsoft Edge and OneDrive, and disables Widgets and Start search web suggestions.",
                    "ProgramsHub.Tweaks.Debloat.bat",
                    true),
                new TweakDefinition(
                    "Explorer",
                    "Shows This PC and Control Panel desktop icons, configures folders in This PC, and changes File Explorer defaults such as hidden files and file extensions.",
                    "ProgramsHub.Tweaks.Explorer.bat",
                    true),
                new TweakDefinition(
                    "Mouse and Keyboard",
                    "Changes pointer precision, keyboard repeat speed, and cursor blinking for the current user. Disables annoying sticky keys.",
                    "ProgramsHub.Tweaks.MouseKeyboard.bat",
                    false),
                new TweakDefinition(
                    "Windows Settings",
                    "Enables Developer Mode, long paths, clipboard history, and selected Start menu options.",
                    "ProgramsHub.Tweaks.Settings.bat",
                    true),
                new TweakDefinition(
                    "Reserved Storage",
                    "Uses DISM to disable Windows Reserved Storage. A Windows restart may be needed.",
                    "ProgramsHub.Tweaks.ReservedStorage.bat",
                    true),
                new TweakDefinition(
                    "Date and Time",
                    "Sets 24-hour time, day-month-year date format, and Monday as the first day of the week for the current user.",
                    "ProgramsHub.Tweaks.DateTime.bat",
                    false),
                new TweakDefinition(
                    "Xbox Game Bar",
                    "Disables Game Bar and game recording, removes the Game Bar app, and blocks its launch protocols. Use Restore to re-enable recording, remove the protocol blocks, and reinstall the app.",
                    "ProgramsHub.Tweaks.DisableGameBar.bat",
                    true,
                    "ProgramsHub.Tweaks.RestoreGameBar.bat"),
                new TweakDefinition(
                    "Narrator",
                    "Stops Narrator, disables its Win+Ctrl+Enter shortcut and automatic startup, and clears Windows screen-reader flags for the current user and sign-in screen.",
                    "ProgramsHub.Tweaks.DisableNarrator.bat",
                    true),
                new TweakDefinition(
                    "User Account Control (UAC)",
                    "Disable turns off UAC prompts and admin approval mode system-wide, reducing Windows protection and potentially affecting Store apps. A restart is required. Restore returns UAC policy values to Windows defaults; review both scripts before running.",
                    "ProgramsHub.Tweaks.DisableUAC.bat",
                    true,
                    "ProgramsHub.Tweaks.RestoreUAC.bat")
            };
        }
    }
}
