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
        public const string PluginVersion = "0.3.5";

        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private bool _visible;
        private Rect _windowRect = new Rect(80f, 80f, 590f, 500f);
        private int _tab;
        private string _status = "Panel loaded.";
        private string _walkSpeedText = "4";
        private string _sprintSpeedText = "8";
        private Vector2 _scroll;
        private bool _infiniteStamina;
        private bool _infiniteHealth;
        private float _nextDiagnosticTime;
        private float _nextStatsUpdateTime;
        private bool _originalGodMode;
        private bool _godModeCaptured;
        private Component _cachedPlayerHealth;
        private Type _cachedPlayerHealthType;
        private bool _noclipEnabled;
        private Component[] _noclipColliders;
        private bool[] _noclipColliderStates;
        private Component _noclipRigidbody;
        private bool _noclipOriginalGravity;
        private bool _noclipOriginalDetectCollisions;
        private bool _noclipOriginalKinematic;
        private Behaviour _noclipPlayerController;
        private bool _noclipOriginalControllerEnabled;
        private bool _noclipControllerStateCaptured;
        private Transform _noclipTransform;
        private static MethodInfo _inputGetKeyMethod;
        private static bool _inputLookupAttempted;

        private void Awake()
        {
            _toggleKey = Config.Bind(
                "General",
                "ToggleKey",
                new KeyboardShortcut(KeyCode.Insert),
                "Key used to open or close the admin panel."
            );

            Logger.LogInfo("REPO Admin Panel " + PluginVersion + " loaded. Toggle key: Insert.");
        }

        private void OnDestroy()
        {
            if (_noclipEnabled)
                DisableNoclip();
        }

        private void Update()
        {
            if (_toggleKey.Value.IsDown())
                _visible = !_visible;

            // Updating reflected player stats every rendered frame is unnecessarily expensive.
            // 10 updates per second is sufficient for stamina/health maintenance.
            if ((_infiniteStamina || _infiniteHealth) && Time.unscaledTime >= _nextStatsUpdateTime)
            {
                _nextStatsUpdateTime = Time.unscaledTime + 0.1f;
                MaintainPlayerStats();
            }

            if (_noclipEnabled)
                MaintainNoclipMovement();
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
            GUILayout.Label("Infinite health uses the PlayerHealth component and the game godMode flag.");
            GUILayout.Label("Health upgrade: use the Health +1 button in the Upgrades tab.");
            GUILayout.Label("Stamina upgrade: use the Stamina +1 button in the Upgrades tab.");
            GUILayout.Space(8f);
            bool stamina = GUILayout.Toggle(_infiniteStamina, "Infinite stamina (experimental)");
            if (stamina != _infiniteStamina)
            {
                _infiniteStamina = stamina;
                SetStatus("Infinite stamina " + (_infiniteStamina ? "enabled" : "disabled") + ".");
            }
            bool health = GUILayout.Toggle(_infiniteHealth, "Infinite health (experimental)");
            if (health != _infiniteHealth)
            {
                _infiniteHealth = health;
                if (_infiniteHealth)
                {
                    CaptureAndSetGodMode(true);
                    SetStatus("Infinite health enabled.");
                }
                else
                {
                    RestoreGodMode();
                    SetStatus("Infinite health disabled.");
                }
            }
            if (GUILayout.Button("Diagnose player components (write to LogOutput.log)"))
                DumpPlayerDiagnostics();
            if (GUILayout.Button("Noclip diagnostics (write to LogOutput.log)"))
                DumpNoclipDiagnostics();
            bool noclip = GUILayout.Toggle(_noclipEnabled, "Noclip (WASD + Space/Ctrl)");
            if (noclip != _noclipEnabled)
            {
                if (noclip) EnableNoclip();
                else DisableNoclip();
            }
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
            if (GUILayout.Button("Tumble Wings +1")) GrantUpgrade("UpgradePlayerTumbleWings");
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


        private void MaintainPlayerStats()
        {
            try
            {
                Component[] components = GetLocalPlayerComponents();
                if (components == null || components.Length == 0) return;

                bool staminaFound = !_infiniteStamina;
                bool healthFound = !_infiniteHealth;
                for (int i = 0; i < components.Length; i++)
                {
                    Component component = components[i];
                    if (component == null) continue;
                    // In this game version PlayerController uses EnergyStart as the stamina cap.
                    if (_infiniteStamina && TryMaintainPair(component, "EnergyCurrent", "EnergyStart")) staminaFound = true;
                    // Keep alternate names as fallbacks for other game versions.
                    if (_infiniteStamina && TryMaintainPair(component, "EnergyCurrent", "EnergyMax")) staminaFound = true;
                    if (_infiniteStamina && TryMaintainPair(component, "energyCurrent", "energyMax")) staminaFound = true;
                    if (_infiniteHealth && TryMaintainPair(component, "healthCurrent", "healthMax")) healthFound = true;
                    if (_infiniteHealth && TryMaintainPair(component, "HealthCurrent", "HealthMax")) healthFound = true;
                }

                if (_infiniteHealth)
                {
                    Component playerHealth = GetLocalPlayerHealthComponent();
                    if (playerHealth != null)
                    {
                        object maxHealth;
                        object currentHealth;
                        if (TryGetMember(playerHealth, "maxHealth", out maxHealth) && maxHealth != null &&
                            TryGetMember(playerHealth, "health", out currentHealth) &&
                            !Equals(currentHealth, maxHealth) &&
                            SetNumericMember(playerHealth, "health", maxHealth))
                            healthFound = true;

                        // godMode is persistent; only write it when it is actually off.
                        object godModeValue;
                        if (TryGetMember(playerHealth, "godMode", out godModeValue) &&
                            godModeValue is bool && !(bool)godModeValue)
                            SetBooleanMember(playerHealth, "godMode", true);
                    }
                }

                if (_infiniteStamina && !staminaFound && Time.unscaledTime >= _nextDiagnosticTime)
                {
                    _nextDiagnosticTime = Time.unscaledTime + 5f;
                    Logger.LogWarning("Infinite stamina is on, but EnergyCurrent/EnergyStart (and fallback EnergyMax) were not found on local player components.");
                }
                if (_infiniteHealth && !healthFound && Time.unscaledTime >= _nextDiagnosticTime)
                {
                    _nextDiagnosticTime = Time.unscaledTime + 5f;
                    Logger.LogWarning("Infinite health is on, but healthCurrent/healthMax were not found on local player components.");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Player stat maintenance failed: " + ex);
            }
        }

        private Component GetLocalPlayerHealthComponent()
        {
            // Cache the component: a scene-wide Resources scan every update can cause
            // noticeable frame-time spikes. Unity's overloaded null check also detects
            // destroyed components after a respawn.
            if (_cachedPlayerHealth != null)
                return _cachedPlayerHealth;

            if (_cachedPlayerHealthType == null)
                _cachedPlayerHealthType = FindType("PlayerHealth");
            Type healthType = _cachedPlayerHealthType;
            if (healthType == null) return null;

            object avatar = GetSingleton("PlayerAvatar");
            Component avatarComponent = avatar as Component;
            if (avatarComponent != null)
            {
                Component health = avatarComponent.GetComponent(healthType);
                if (health != null)
                {
                    _cachedPlayerHealth = health;
                    return health;
                }
                health = avatarComponent.GetComponentInChildren(healthType, true);
                if (health != null)
                {
                    _cachedPlayerHealth = health;
                    return health;
                }
            }

            // Fallback: find the PlayerHealth instance whose playerAvatar reference is local.
            if (avatar != null)
            {
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(healthType);
                for (int i = 0; i < all.Length; i++)
                {
                    Component candidate = all[i] as Component;
                    if (candidate == null || candidate.gameObject == null || !candidate.gameObject.scene.IsValid()) continue;
                    object owner;
                    if (TryGetMember(candidate, "playerAvatar", out owner) && ReferenceEquals(owner, avatar))
                    {
                        _cachedPlayerHealth = candidate;
                        return candidate;
                    }
                }
            }
            return null;
        }

        private void CaptureAndSetGodMode(bool enabled)
        {
            Component playerHealth = GetLocalPlayerHealthComponent();
            if (playerHealth == null) return;
            object current;
            if (!_godModeCaptured && TryGetMember(playerHealth, "godMode", out current) && current is bool)
            {
                _originalGodMode = (bool)current;
                _godModeCaptured = true;
            }
            object currentGodMode;
            if (!TryGetMember(playerHealth, "godMode", out currentGodMode) ||
                !(currentGodMode is bool) || (bool)currentGodMode != enabled)
                SetBooleanMember(playerHealth, "godMode", enabled);
        }

        private void RestoreGodMode()
        {
            if (!_godModeCaptured) return;
            Component playerHealth = GetLocalPlayerHealthComponent();
            if (playerHealth != null) SetBooleanMember(playerHealth, "godMode", _originalGodMode);
            _godModeCaptured = false;
            _cachedPlayerHealth = null;
        }

        private static bool SetBooleanMember(object target, string name, bool value)
        {
            if (target == null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.CanWrite && property.PropertyType == typeof(bool))
            {
                property.SetValue(target, value, null);
                return true;
            }
            FieldInfo field = type.GetField(name, flags);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(target, value);
                return true;
            }
            return false;
        }

        private static bool TryMaintainPair(object target, string currentName, string maxName)
        {
            object maxValue;
            if (!TryGetMember(target, maxName, out maxValue) || maxValue == null) return false;
            Type valueType = maxValue.GetType();
            if (!IsNumeric(valueType)) return false;
            return SetNumericMember(target, currentName, maxValue);
        }

        private static bool TryGetMember(object target, string name, out object value)
        {
            value = null;
            if (target == null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.CanRead) { value = property.GetValue(target, null); return true; }
            FieldInfo field = type.GetField(name, flags);
            if (field != null) { value = field.GetValue(target); return true; }
            return false;
        }

        private static bool SetNumericMember(object target, string name, object value)
        {
            if (target == null || value == null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.CanWrite && IsNumeric(property.PropertyType))
            {
                property.SetValue(target, Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture), null);
                return true;
            }
            FieldInfo field = type.GetField(name, flags);
            if (field != null && IsNumeric(field.FieldType))
            {
                field.SetValue(target, Convert.ChangeType(value, field.FieldType, CultureInfo.InvariantCulture));
                return true;
            }
            return false;
        }

        private static bool IsNumeric(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            return type == typeof(float) || type == typeof(double) || type == typeof(int) ||
                   type == typeof(uint) || type == typeof(long) || type == typeof(short);
        }

        private static Component[] GetLocalPlayerComponents()
        {
            object controller = GetSingleton("PlayerController");
            Component root = controller as Component;
            if (root == null)
            {
                object avatar = GetSingleton("PlayerAvatar");
                root = avatar as Component;
            }
            return root == null ? new Component[0] : root.GetComponentsInChildren<Component>(true);
        }


        private void EnableNoclip()
        {
            try
            {
                object controller = GetSingleton("PlayerController");
                Component root = controller as Component;
                if (root == null) root = GetSingleton("PlayerAvatar") as Component;
                if (root == null)
                {
                    SetStatus("Local player not found. Enter a level, then enable noclip.");
                    return;
                }

                Type colliderType = FindType("Collider");
                if (colliderType == null)
                {
                    SetStatus("Unity Collider type not found; noclip was not enabled.");
                    return;
                }

                _noclipTransform = root.transform;
                _noclipColliders = root.GetComponentsInChildren(colliderType, true);
                _noclipColliderStates = new bool[_noclipColliders.Length];
                for (int i = 0; i < _noclipColliders.Length; i++)
                {
                    _noclipColliderStates[i] = GetBoolMember(_noclipColliders[i], "enabled", true);
                    SetBoolMember(_noclipColliders[i], "enabled", false);
                }

                Type rigidbodyType = FindType("Rigidbody");
                _noclipRigidbody = rigidbodyType == null ? null : root.GetComponentInChildren(rigidbodyType, true);
                if (_noclipRigidbody != null)
                {
                    _noclipOriginalGravity = GetBoolMember(_noclipRigidbody, "useGravity", true);
                    _noclipOriginalDetectCollisions = GetBoolMember(_noclipRigidbody, "detectCollisions", true);
                    _noclipOriginalKinematic = GetBoolMember(_noclipRigidbody, "isKinematic", false);
                    SetBoolMember(_noclipRigidbody, "useGravity", false);
                    SetBoolMember(_noclipRigidbody, "detectCollisions", false);
                    SetBoolMember(_noclipRigidbody, "isKinematic", true);
                }

                // R.E.P.O. also applies its own gravity and movement in PlayerController.
                // Pause that component while noclip is active, then restore its exact state.
                Component playerController = controller as Component;
                if (playerController == null)
                {
                    Type playerControllerType = FindType("PlayerController");
                    if (playerControllerType != null)
                        playerController = root.GetComponentInChildren(playerControllerType, true);
                }

                _noclipPlayerController = playerController as Behaviour;
                if (_noclipPlayerController != null)
                {
                    _noclipOriginalControllerEnabled = _noclipPlayerController.enabled;
                    _noclipControllerStateCaptured = true;
                    _noclipPlayerController.enabled = false;
                }

                _noclipEnabled = true;
                SetStatus("Noclip enabled. Move with WASD, Space and Left Ctrl; toggle it off to restore collisions.");
            }
            catch (Exception ex)
            {
                _noclipEnabled = false;
                RestoreNoclipPhysics();
                SetStatus("Could not enable noclip: " + ex.GetBaseException().Message);
                Logger.LogError("Noclip enable failed: " + ex);
            }
        }

        private void DisableNoclip()
        {
            _noclipEnabled = false;
            RestoreNoclipPhysics();
            SetStatus("Noclip disabled; original player collisions and gravity restored.");
        }

        private void RestoreNoclipPhysics()
        {
            if (_noclipColliders != null && _noclipColliderStates != null)
            {
                int count = Math.Min(_noclipColliders.Length, _noclipColliderStates.Length);
                for (int i = 0; i < count; i++)
                {
                    if (_noclipColliders[i] != null)
                        SetBoolMember(_noclipColliders[i], "enabled", _noclipColliderStates[i]);
                }
            }
            if (_noclipRigidbody != null)
            {
                SetBoolMember(_noclipRigidbody, "useGravity", _noclipOriginalGravity);
                SetBoolMember(_noclipRigidbody, "detectCollisions", _noclipOriginalDetectCollisions);
                SetBoolMember(_noclipRigidbody, "isKinematic", _noclipOriginalKinematic);
            }
            if (_noclipPlayerController != null && _noclipControllerStateCaptured)
                _noclipPlayerController.enabled = _noclipOriginalControllerEnabled;

            _noclipPlayerController = null;
            _noclipControllerStateCaptured = false;
            _noclipColliders = null;
            _noclipColliderStates = null;
            _noclipRigidbody = null;
            _noclipTransform = null;
        }

        private void MaintainNoclipMovement()
        {
            if (_noclipTransform == null)
            {
                DisableNoclip();
                return;
            }

            // Fly relative to the view direction, including camera pitch.
            Camera viewCamera = Camera.main;
            Transform view = viewCamera != null ? viewCamera.transform : _noclipTransform;

            Vector3 forward = view.forward;
            Vector3 right = view.right;

            Vector3 direction = Vector3.zero;
            if (IsNoclipKeyPressed(KeyCode.W)) direction += forward;
            if (IsNoclipKeyPressed(KeyCode.S)) direction -= forward;
            if (IsNoclipKeyPressed(KeyCode.D)) direction += right;
            if (IsNoclipKeyPressed(KeyCode.A)) direction -= right;
            if (IsNoclipKeyPressed(KeyCode.Space)) direction += Vector3.up;
            if (IsNoclipKeyPressed(KeyCode.LeftControl)) direction += Vector3.down;

            if (direction.sqrMagnitude > 1f) direction.Normalize();
            _noclipTransform.position += direction * 8f * Time.unscaledDeltaTime;
        }

        private static bool IsNoclipKeyPressed(KeyCode key)
        {
            try
            {
                if (!_inputLookupAttempted)
                {
                    _inputLookupAttempted = true;
                    Type inputType = Type.GetType("UnityEngine.Input, UnityEngine.InputLegacyModule");
                    if (inputType == null)
                    {
                        System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                        for (int i = 0; i < assemblies.Length && inputType == null; i++)
                            inputType = assemblies[i].GetType("UnityEngine.Input", false);
                    }

                    if (inputType != null)
                        _inputGetKeyMethod = inputType.GetMethod(
                            "GetKey",
                            BindingFlags.Public | BindingFlags.Static,
                            null,
                            new Type[] { typeof(KeyCode) },
                            null);
                }

                if (_inputGetKeyMethod == null)
                    return false;

                object result = _inputGetKeyMethod.Invoke(null, new object[] { key });
                return result is bool && (bool)result;
            }
            catch
            {
                return false;
            }
        }

        private static bool GetBoolMember(object target, string memberName, bool fallback)
        {
            if (target == null) return fallback;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = target.GetType();
            try
            {
                PropertyInfo property = type.GetProperty(memberName, flags);
                if (property != null && property.CanRead && property.PropertyType == typeof(bool))
                    return (bool)property.GetValue(target, null);
                FieldInfo field = type.GetField(memberName, flags);
                if (field != null && field.FieldType == typeof(bool))
                    return (bool)field.GetValue(target);
            }
            catch { }
            return fallback;
        }

        private static bool SetBoolMember(object target, string memberName, bool value)
        {
            if (target == null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            Type type = target.GetType();
            try
            {
                PropertyInfo property = type.GetProperty(memberName, flags);
                if (property != null && property.CanWrite && property.PropertyType == typeof(bool))
                {
                    property.SetValue(target, value, null);
                    return true;
                }
                FieldInfo field = type.GetField(memberName, flags);
                if (field != null && field.FieldType == typeof(bool))
                {
                    field.SetValue(target, value);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void DumpNoclipDiagnostics()
        {
            try
            {
                Component[] components = GetLocalPlayerComponents();
                Logger.LogInfo("========== ADMIN PANEL NOCLIP DIAGNOSTICS ==========");
                Logger.LogInfo("Local player components: " + (components == null ? 0 : components.Length));
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                if (components != null)
                {
                    for (int i = 0; i < components.Length; i++)
                    {
                        Component c = components[i];
                        if (c == null) continue;
                        Type t = c.GetType();
                        string typeName = t.FullName ?? t.Name;
                        Behaviour behaviour = c as Behaviour;
                        string enabledState = behaviour == null ? "n/a" : behaviour.enabled.ToString();
                        Logger.LogInfo("NOCLIP COMPONENT: " + typeName + " | object=" + c.gameObject.name +
                                       " | enabled=" + enabledState + " | active=" + c.gameObject.activeInHierarchy);

                        for (Type current = t; current != null; current = current.BaseType)
                        {
                            FieldInfo[] fields;
                            try { fields = current.GetFields(flags | BindingFlags.DeclaredOnly); }
                            catch { continue; }
                            for (int j = 0; j < fields.Length; j++)
                            {
                                string n = fields[j].Name.ToLowerInvariant();
                                if (n.Contains("collider") || n.Contains("rigidbody") || n.Contains("velocity") ||
                                    n.Contains("gravity") || n.Contains("ground") || n.Contains("jump") ||
                                    n.Contains("move") || n.Contains("physics") || n.Contains("collision") ||
                                    n.Contains("controller") || n.Contains("tumble") || n.Contains("fly") ||
                                    n.Contains("noclip") || n.Contains("transform"))
                                {
                                    string value = "<unreadable>";
                                    try
                                    {
                                        object v = fields[j].GetValue(c);
                                        value = v == null ? "null" : v.ToString();
                                    }
                                    catch { }
                                    Logger.LogInfo("  NOCLIP FIELD " + fields[j].FieldType.Name + " " +
                                                   fields[j].Name + " = " + value);
                                }
                            }
                            PropertyInfo[] props;
                            try { props = current.GetProperties(flags | BindingFlags.DeclaredOnly); }
                            catch { continue; }
                            for (int j = 0; j < props.Length; j++)
                            {
                                string n = props[j].Name.ToLowerInvariant();
                                if (n.Contains("collider") || n.Contains("rigidbody") || n.Contains("velocity") ||
                                    n.Contains("gravity") || n.Contains("ground") || n.Contains("jump") ||
                                    n.Contains("move") || n.Contains("physics") || n.Contains("collision") ||
                                    n.Contains("controller") || n.Contains("tumble") || n.Contains("fly") ||
                                    n.Contains("noclip"))
                                    Logger.LogInfo("  NOCLIP PROPERTY " + props[j].PropertyType.Name + " " + props[j].Name);
                            }
                        }
                    }
                }

                // Inspect Unity physics components by reflection. This avoids requiring
                // a direct UnityEngine.PhysicsModule reference in the project file.
                object controller = GetSingleton("PlayerController");
                Component root = controller as Component;
                if (root == null) root = GetSingleton("PlayerAvatar") as Component;
                if (root != null)
                {
                    DumpPhysicsComponentType(root, "Collider", "COLLIDER", new string[] { "enabled", "isTrigger" });
                    DumpPhysicsComponentType(root, "Rigidbody", "RIGIDBODY", new string[] { "isKinematic", "useGravity" });
                    DumpPhysicsComponentType(root, "CharacterController", "CHARACTER CONTROLLER", new string[] { "enabled", "isGrounded" });
                }
                Logger.LogInfo("========== END NOCLIP DIAGNOSTICS ==========");
                SetStatus("Noclip diagnostics written to BepInEx/LogOutput.log. Send the log file.");
            }
            catch (Exception ex)
            {
                SetStatus("Noclip diagnostics failed: " + ex.GetBaseException().Message);
                Logger.LogError("Noclip diagnostics failed: " + ex);
            }
        }

        private void DumpPhysicsComponentType(Component root, string typeName, string label, string[] members)
        {
            Type componentType = FindType(typeName);
            if (componentType == null)
            {
                Logger.LogInfo("LOCAL HIERARCHY " + label + " TYPE NOT FOUND: " + typeName);
                return;
            }

            Component[] found = root.GetComponentsInChildren(componentType, true);
            Logger.LogInfo("LOCAL HIERARCHY " + label + "S: " + found.Length);
            for (int i = 0; i < found.Length; i++)
            {
                Component item = found[i];
                if (item == null) continue;
                string details = "";
                for (int j = 0; j < members.Length; j++)
                {
                    object value;
                    if (TryGetMember(item, members[j], out value))
                        details += " | " + members[j] + "=" + (value == null ? "null" : value.ToString());
                }
                Logger.LogInfo("  " + label + " " + item.GetType().Name + " | " + item.name + details);
            }
        }

        private void DumpPlayerDiagnostics()
        {
            try
            {
                Component[] components = GetLocalPlayerComponents();
                Logger.LogInfo("========== ADMIN PANEL PLAYER DIAGNOSTICS ==========");
                Logger.LogInfo("Found local player components: " + (components == null ? 0 : components.Length));
                if (components != null)
                {
                    for (int i = 0; i < components.Length; i++)
                    {
                        Component c = components[i];
                        if (c == null) continue;
                        Type t = c.GetType();
                        Logger.LogInfo("COMPONENT: " + t.FullName + " on " + c.gameObject.name);
                        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                        for (Type current = t; current != null; current = current.BaseType)
                        {
                            FieldInfo[] fields = current.GetFields(flags | BindingFlags.DeclaredOnly);
                            for (int j = 0; j < fields.Length; j++)
                            {
                                string n = fields[j].Name.ToLowerInvariant();
                                if (n.Contains("health") || n.Contains("energy") || n.Contains("stamina") || n.Contains("collider") || n.Contains("move") || n.Contains("clip"))
                                    Logger.LogInfo("  FIELD " + fields[j].FieldType.Name + " " + fields[j].Name);
                            }
                            PropertyInfo[] props = current.GetProperties(flags | BindingFlags.DeclaredOnly);
                            for (int j = 0; j < props.Length; j++)
                            {
                                string n = props[j].Name.ToLowerInvariant();
                                if (n.Contains("health") || n.Contains("energy") || n.Contains("stamina") || n.Contains("collider") || n.Contains("move") || n.Contains("clip"))
                                    Logger.LogInfo("  PROPERTY " + props[j].PropertyType.Name + " " + props[j].Name);
                            }
                        }
                    }
                }
                Logger.LogInfo("========== SCENE-WIDE HEALTH DIAGNOSTICS ==========");
                DumpSceneHealthDiagnostics();
                Logger.LogInfo("========== END ADMIN PANEL DIAGNOSTICS ==========");
                SetStatus("Player and scene-wide diagnostics written to BepInEx/LogOutput.log.");
            }
            catch (Exception ex) { SetStatus("Diagnostics failed: " + ex.GetBaseException().Message); Logger.LogError(ex.ToString()); }
        }


        private void DumpSceneHealthDiagnostics()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            int componentMatches = 0;
            Component[] allComponents;
            try { allComponents = Resources.FindObjectsOfTypeAll<Component>(); }
            catch (Exception ex)
            {
                Logger.LogWarning("Could not enumerate scene components: " + ex.GetBaseException().Message);
                allComponents = new Component[0];
            }

            if (allComponents != null)
            {
                for (int i = 0; i < allComponents.Length; i++)
                {
                    Component c = allComponents[i];
                    if (c == null || c.gameObject == null || !c.gameObject.scene.IsValid()) continue;
                    Type t = c.GetType();
                    bool typeMatch = t.Name.IndexOf("health", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     t.Name.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool memberMatch = false;
                    for (Type current = t; current != null; current = current.BaseType)
                    {
                        FieldInfo[] fields;
                        try { fields = current.GetFields(flags | BindingFlags.DeclaredOnly); }
                        catch { continue; }
                        for (int j = 0; j < fields.Length; j++)
                        {
                            string name = fields[j].Name;
                            if (name.IndexOf("health", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                memberMatch = true;
                                Logger.LogInfo("  SCENE FIELD " + fields[j].FieldType.Name + " " + name);
                            }
                        }
                        PropertyInfo[] props;
                        try { props = current.GetProperties(flags | BindingFlags.DeclaredOnly); }
                        catch { continue; }
                        for (int j = 0; j < props.Length; j++)
                        {
                            string name = props[j].Name;
                            if (name.IndexOf("health", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("damage", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                memberMatch = true;
                                Logger.LogInfo("  SCENE PROPERTY " + props[j].PropertyType.Name + " " + name);
                            }
                        }
                    }
                    if (typeMatch || memberMatch)
                    {
                        componentMatches++;
                        Logger.LogInfo("SCENE COMPONENT: " + t.FullName + " on " + c.gameObject.name +
                                       " | active=" + c.gameObject.activeInHierarchy);
                    }
                }
            }
            Logger.LogInfo("Scene components matching health/damage: " + componentMatches);

            int typeMatches = 0;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try { types = assemblies[i].GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                catch { continue; }
                if (types == null) continue;
                for (int j = 0; j < types.Length; j++)
                {
                    Type t = types[j];
                    if (t == null) continue;
                    string typeName = t.Name;
                    if (typeName.IndexOf("health", StringComparison.OrdinalIgnoreCase) < 0 &&
                        typeName.IndexOf("damage", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    typeMatches++;
                    Logger.LogInfo("GAME TYPE: " + t.FullName + " [" + t.Assembly.GetName().Name + "]");
                    try
                    {
                        FieldInfo[] fields = t.GetFields(flags);
                        for (int k = 0; k < fields.Length; k++)
                            Logger.LogInfo("  TYPE FIELD " + fields[k].FieldType.Name + " " + fields[k].Name);
                        PropertyInfo[] props = t.GetProperties(flags);
                        for (int k = 0; k < props.Length; k++)
                            Logger.LogInfo("  TYPE PROPERTY " + props[k].PropertyType.Name + " " + props[k].Name);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning("Could not inspect type " + t.FullName + ": " + ex.GetBaseException().Message);
                    }
                }
            }
            Logger.LogInfo("Loaded health/damage-named types: " + typeMatches);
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

