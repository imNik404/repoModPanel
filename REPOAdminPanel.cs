using System;
using System.Globalization;
using System.Reflection;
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
        public const string PluginVersion = "0.2.1";

        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private bool _visible;
        private Rect _windowRect = new Rect(80f, 80f, 590f, 500f);
        private int _tab;
        private string _status = "Panel loaded.";
        private string _walkSpeedText = "4";
        private string _sprintSpeedText = "8";
        private Vector2 _scroll;

        private void Awake()
        {
            _toggleKey = Config.Bind(
                "General",
                "ToggleKey",
                new KeyboardShortcut(KeyCode.Insert),
                "Key used to open or close the admin panel."
            );

            Logger.LogInfo("REPO Admin Panel 0.2.1 loaded. Toggle key: Insert.");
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

            GUILayout.BeginHorizontal();
            DrawTabButton("Player", 0);
            DrawTabButton("Upgrades", 1);
            DrawTabButton("World", 2);
            DrawTabButton("Players", 3);
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            GUILayout.Space(8f);

            switch (_tab)
            {
                case 0: DrawPlayerTab(); break;
                case 1: DrawUpgradesTab(); break;
                case 2: DrawWorldTab(); break;
                case 3: DrawPlayersTab(); break;
            }

            GUILayout.EndScrollView();
            GUILayout.Space(6f);
            GUILayout.Label("Status: " + _status);

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(100f)))
                _visible = false;
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private void DrawTabButton(string label, int tab)
        {
            GUI.enabled = _tab != tab;
            if (GUILayout.Button(label, GUILayout.Height(28f)))
                _tab = tab;
            GUI.enabled = true;
        }

        private void DrawPlayerTab()
        {
            GUILayout.Label("PLAYER — YOUR CHARACTER");
            GUILayout.Label("Walk speed");
            _walkSpeedText = GUILayout.TextField(_walkSpeedText, GUILayout.Width(120f));
            GUILayout.Label("Sprint speed");
            _sprintSpeedText = GUILayout.TextField(_sprintSpeedText, GUILayout.Width(120f));

            if (GUILayout.Button("Apply speed"))
                ApplySpeeds();

            GUILayout.Space(10f);
            GUILayout.Label("Scale / hitbox: not connected yet. Changing only the visual size would not correctly change the hitbox or multiplayer state.");
            GUILayout.Label("Health: use the Health upgrade button in the Upgrades tab.");
            GUILayout.Label("Stamina: use the Stamina upgrade button in the Upgrades tab.");
        }

        private void DrawUpgradesTab()
        {
            GUILayout.Label("UPGRADES — applied to your player");
            GUILayout.Label("Upgrade buttons use the game's PunManager methods. In multiplayer, host permissions may be required.");

            if (GUILayout.Button("Extra Jump +1")) GrantUpgrade("UpgradePlayerExtraJump");
            if (GUILayout.Button("Sprint Speed +1")) GrantUpgrade("UpgradePlayerSprintSpeed");
            if (GUILayout.Button("Health +1")) GrantUpgrade("UpgradePlayerHealth");
            if (GUILayout.Button("Stamina +1")) GrantUpgrade("UpgradePlayerEnergy");
            if (GUILayout.Button("Grab Range +1")) GrantUpgrade("UpgradePlayerGrabRange");
            if (GUILayout.Button("Grab Strength +1")) GrantUpgrade("UpgradePlayerGrabStrength");
            if (GUILayout.Button("Throw Strength +1")) GrantUpgrade("UpgradePlayerThrowStrength");
            if (GUILayout.Button("Tumble Launch +1")) GrantUpgrade("UpgradePlayerTumbleLaunch");
        }

        private void DrawWorldTab()
        {
            GUILayout.Label("WORLD");
            GUILayout.Label("World gravity and global difficulty are not connected yet.");
            GUILayout.Label("I am leaving these controls disabled until their game methods and host/network behavior are verified.");
        }

        private void DrawPlayersTab()
        {
            GUILayout.Label("PLAYERS");
            GUILayout.Label("Current build targets your own player only.");
            GUILayout.Label("Selecting and modifying other players requires verified player-list and network-authority handling.");
        }

        private void ApplySpeeds()
        {
            float walk;
            float sprint;

            if (!float.TryParse(_walkSpeedText, NumberStyles.Float, CultureInfo.InvariantCulture, out walk) ||
                !float.TryParse(_sprintSpeedText, NumberStyles.Float, CultureInfo.InvariantCulture, out sprint) ||
                walk <= 0f || sprint <= 0f || walk > 100f || sprint > 100f)
            {
                SetStatus("Enter valid speeds from 0.1 to 100.");
                return;
            }

            object controller = GetSingleton("PlayerController");
            if (controller == null)
            {
                SetStatus("PlayerController.instance not found. Enter a level and try again.");
                return;
            }

            bool walkSet = SetMember(controller, "MoveSpeed", walk);
            bool sprintSet = SetMember(controller, "SprintSpeed", sprint);

            if (walkSet || sprintSet)
                SetStatus("Speed values applied to the local PlayerController.");
            else
                SetStatus("Could not find MoveSpeed / SprintSpeed on PlayerController.");
        }

        private void GrantUpgrade(string methodName)
        {
            try
            {
                object avatar = GetSingleton("PlayerAvatar");
                if (avatar == null)
                {
                    SetStatus("PlayerAvatar.instance not found. Enter a level and try again.");
                    return;
                }

                Type semiFunc = FindType("SemiFunc");
                if (semiFunc == null)
                {
                    SetStatus("SemiFunc type not found in the loaded game assemblies.");
                    return;
                }

                MethodInfo getSteamId = FindMethod(semiFunc, "PlayerGetSteamID", 1);
                if (getSteamId == null)
                {
                    SetStatus("PlayerGetSteamID method not found.");
                    return;
                }

                object steamIdObject = getSteamId.Invoke(null, new object[] { avatar });
                if (steamIdObject == null)
                {
                    SetStatus("Could not read the player's Steam ID.");
                    return;
                }

                string steamId = steamIdObject.ToString();
                object punManager = GetSingleton("PunManager");
                if (punManager == null)
                {
                    SetStatus("PunManager.instance not found. Enter a level and try again.");
                    return;
                }

                MethodInfo upgrade = FindMethod(punManager.GetType(), methodName, 2);
                if (upgrade == null)
                {
                    SetStatus(methodName + " method not found in this game version.");
                    return;
                }

                ParameterInfo[] parameters = upgrade.GetParameters();
                object steamIdArgument = ConvertArgument(steamId, parameters[0].ParameterType);
                object amountArgument = ConvertArgument("1", parameters[1].ParameterType);
                upgrade.Invoke(punManager, new object[] { steamIdArgument, amountArgument });

                // Some game versions need the dictionaries synchronized after changing an upgrade.
                MethodInfo sync = FindMethod(punManager.GetType(), "SyncAllDictionaries", 0);
                if (sync != null)
                    sync.Invoke(punManager, null);

                SetStatus(methodName + " called for your player (+1). Check the in-game upgrade/stat display.");
                Logger.LogInfo("Admin Panel invoked " + methodName + " for Steam ID " + steamId + ".");
            }
            catch (Exception ex)
            {
                SetStatus("Upgrade failed: " + ex.GetBaseException().Message);
                Logger.LogError("Upgrade call failed (" + methodName + "): " + ex);
            }
        }

        private static object ConvertArgument(string value, Type targetType)
        {
            if (targetType == typeof(string)) return value;
            return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        }

        private static object GetSingleton(string typeName)
        {
            Type type = FindType(typeName);
            if (type == null) return null;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            PropertyInfo property = type.GetProperty("instance", flags);
            if (property != null) return property.GetValue(null, null);

            FieldInfo field = type.GetField("instance", flags);
            if (field != null) return field.GetValue(null);

            return null;
        }

        private static Type FindType(string typeName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try { types = assemblies[i].GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                catch { continue; }

                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type != null && type.Name == typeName)
                        return type;
                }
            }
            return null;
        }

        private static MethodInfo FindMethod(Type type, string methodName, int parameterCount)
        {
            if (type == null) return null;
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                                                   BindingFlags.Instance | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == methodName && methods[i].GetParameters().Length == parameterCount)
                    return methods[i];
            }
            return null;
        }

        private static bool SetMember(object target, string memberName, float value)
        {
            if (target == null) return false;
            Type type = target.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            PropertyInfo property = type.GetProperty(memberName, flags);
            if (property != null && property.CanWrite)
            {
                property.SetValue(target, Convert.ChangeType(value, property.PropertyType), null);
                return true;
            }

            FieldInfo field = type.GetField(memberName, flags);
            if (field != null)
            {
                field.SetValue(target, Convert.ChangeType(value, field.FieldType));
                return true;
            }

            return false;
        }

        private void SetStatus(string message)
        {
            _status = message;
            Logger.LogInfo("[Admin Panel] " + message);
        }
    }
}
