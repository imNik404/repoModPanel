using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace REPOAdminPanel
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class REPOAdminPanelPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.openai.repo.adminpanel";
        public const string PluginName = "REPO Admin Panel";
        public const string PluginVersion = "0.1.0";

        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private bool _visible;
        private Rect _windowRect = new Rect(80f, 80f, 560f, 430f);
        private int _tab;
        private string _status = "UI loaded. Game controls are not wired yet.";

        private void Awake()
        {
            _toggleKey = Config.Bind(
                "General",
                "ToggleKey",
                new KeyboardShortcut(KeyCode.Insert),
                "Key used to open or close the admin panel."
            );
            Logger.LogInfo("REPO Admin Panel loaded. Toggle key: Insert.");
        }

        private void Update()
        {
            if (_toggleKey.Value.IsDown())
                _visible = !_visible;
        }

        private void OnGUI()
        {
            if (!_visible) return;
            _windowRect = GUI.Window(719204, _windowRect, DrawWindow, "R.E.P.O. ADMIN PANEL");
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("Build " + PluginVersion + "  |  Toggle: INSERT");
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            DrawTabButton("Player", 0);
            DrawTabButton("Upgrades", 1);
            DrawTabButton("World", 2);
            DrawTabButton("Players", 3);
            GUILayout.EndHorizontal();
            GUILayout.Space(10f);

            switch (_tab)
            {
                case 0: DrawPlayerTab(); break;
                case 1: DrawUpgradesTab(); break;
                case 2: DrawWorldTab(); break;
                case 3: DrawPlayersTab(); break;
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("Status: " + _status);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(100f))) _visible = false;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private void DrawTabButton(string label, int tab)
        {
            GUI.enabled = _tab != tab;
            if (GUILayout.Button(label, GUILayout.Height(28f))) _tab = tab;
            GUI.enabled = true;
        }

        private void DrawPlayerTab()
        {
            GUILayout.Label("PLAYER");
            GUILayout.Label("Speed override: pending game-method integration");
            GUILayout.Label("Player scale / hitbox: pending game-method integration");
            GUILayout.Label("Health and stamina: pending game-method integration");
            GUILayout.Space(8f);
            GUILayout.Label("These controls are intentionally not simulated: they will be connected only after the exact game APIs and network authority are verified.");
        }

        private void DrawUpgradesTab()
        {
            GUILayout.Label("UPGRADES");
            GUILayout.Label("Upgrade identifiers found in the game assembly include:");
            GUILayout.Label("playerUpgradeHealth, playerUpgradeStamina, playerUpgradeExtraJump, playerUpgradeSpeed");
            GUILayout.Label("Grant / remove actions are not enabled until their actual methods and host requirements are verified.");
        }

        private void DrawWorldTab()
        {
            GUILayout.Label("WORLD");
            GUILayout.Label("Gravity override identifier found: SetGravityOverride");
            GUILayout.Label("World gravity controls are pending method and multiplayer validation.");
        }

        private void DrawPlayersTab()
        {
            GUILayout.Label("PLAYERS");
            GUILayout.Label("Player lookup identifiers found: PlayerAvatarGetFromSteamID / PlayerAvatarGetFromPhotonID");
            GUILayout.Label("Player selection and remote actions are pending network-authority checks.");
        }
    }
}
