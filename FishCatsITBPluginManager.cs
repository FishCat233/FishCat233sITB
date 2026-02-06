using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime.VersionSpecific.Class;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FishCat233sITB
{
    public class PluginManager : MonoBehaviour
    {
        public static PluginManager Instance { get; private set; }
        public static ManualLogSource Log => Plugin.Log;

        private Harmony _harmonyInstance;

        // --- 菜单控制字段 ---
        private bool _menuVisible = false;
        private Vector2 _scrollPosition = Vector2.zero;
        private int _currentTab = 0;
        private readonly string[] _tabNames = { "Item", "Teleport", "Other", "MultiPlayer Rooms" };

        // --- 物品相关 ---
        private string _searchItemString = ""; // 物品搜索框
        private int _spawnMethodSelected = 0; // 物品生成方式 0-1
        private readonly string[] _spawnMethodNames = { "On ground", "Inventory" };

        // --- 玩家列表相关 ---
        private List<GameObject> _playerObjects = new();
        private GameObject _selectedPlayerObject = null;
        private float _nextPlayerRefreshTime = 0f;
        private const float PLAYER_LIST_REFRESH_INTERVAL = 2.0f; // 每2秒刷新一次玩家列表

        // --- 传送功能相关字段 ---
        private GameObject _playerToTeleport = null;    // 要被传送的玩家
        private GameObject _teleportDestinationPlayer = null; // 目的地玩家
        private float _verticalOffset = 1.0f; // 垂直偏移，避免重叠（通常为玩家胶囊体高度的一半）

        // --- 物品列表 ---
        private List<string> _availableItems = new List<string>()
    {
        "Flashlight",
        "Radio",
        "AlmondWater",
        "Bucket",
        "CalmingPills",
        "Candle",
        "Cassete",
        "Dart",
        "Ear",
        "KeysGroup",
        "Extinguisher",
        "Eye",
        "Fingers",
        "Foot",
        "Fuse",
        "Gear",
        "GeigerCounter",
        "Hammer",
        "Hand",
        "Head",
        "MedallionFish",
        "MedallionParrot",
        "MedallionRat",
        "MetalDetector",
        "MothJelly",
        "MotionSensor",
        "Nose",
        "PetrolCanEmpty",
        "PetrolCanFilled",
        "Plier",
        "ProtectionSuit",
        "RedAccesCard",
        "ScrewDriver",
        "SmallKey",
        "SprayCan",
        "Teeth",
        "Valve",
        "Pesticide",
        "IndustrialScissors",
        "Diskette",
        "BlueBook",
        "RedBook",
        "GreenBook",
        "Chalice_Air",
        "Chalice_Earth",
        "Chalice_Fire",
        "Chalice_Water",
        "DoorKey",
        "ClockHands"
    };

        // --- 多人房间相关 ---
        private bool _overrideRoomSettings = false;
        private int _maxPlayer = 5;
        private int _lobbyType = 2;

        public PluginManager(IntPtr ptr) : base(ptr)
        {
            Instance = this;

            _harmonyInstance = new Harmony($"{MyPluginInfo.PLUGIN_GUID}.RoomPatch");

            var originalMethod = AccessTools.Method(typeof(GameNetworkManager), "CreateGameRoom");
            var prefixMethod = new HarmonyMethod(AccessTools.Method(
                typeof(PluginManager), nameof(CreateGameRoom_Prefix)));

            if (originalMethod != null && prefixMethod != null)
            {
                _harmonyInstance.Patch(originalMethod, prefix: prefixMethod);
                Log.LogInfo("Room patch activate.");
            }
        }

        internal static GameObject Create(string name)
        {
            var gameObject = new GameObject(name);
            DontDestroyOnLoad(gameObject);

            // Create mono component at runtime
            var component = new PluginManager(gameObject.AddComponent(Il2CppType.Of<PluginManager>()).Pointer);
            //gameObject.AddComponent<PluginManager>();

            return gameObject;
        }

        private void Update()
        {
            if (Keyboard.current[Plugin.Instance.ToggleMenu.Value].wasPressedThisFrame)
            {
                _menuVisible = !_menuVisible;
                Log.LogMessage($"菜单状态: {_menuVisible}");
            }

            if (Time.time > _nextPlayerRefreshTime)
            {
                RefreshPlayerList();
                _nextPlayerRefreshTime = Time.time + PLAYER_LIST_REFRESH_INTERVAL;
            }
        }

        private void OnDestory()
        {
            _harmonyInstance?.UnpatchSelf();
        }

        private void RefreshPlayerList()
        {
            try
            {
                // 通过标签查找所有玩家对象
                var foundPlayers = GameObject.FindGameObjectsWithTag("Player");
                _playerObjects.Clear();
                _playerObjects.AddRange(foundPlayers);

                // 如果当前选中的玩家已不在列表中，则取消选中
                if (_selectedPlayerObject != null && !_playerObjects.Contains(_selectedPlayerObject))
                {
                    _selectedPlayerObject = null;
                }

                // 自动选择本地玩家（主摄像机所附着的玩家）
                if (_selectedPlayerObject == null && Camera.main != null)
                {
                    var cameraParent = Camera.main.transform.root?.gameObject;
                    if (cameraParent != null && _playerObjects.Contains(cameraParent))
                    {
                        _selectedPlayerObject = cameraParent;
                    }
                }
            }
            catch (Exception e)
            {
                Log.LogError($"刷新玩家列表时出错: {e}");
            }
        }

        #region UI
        private void OnGUI()
        {
            if (!_menuVisible) return;
            // 主窗口
            GUI.Box(new Rect(20, 20, 450, 550), "FishCatsITB");

            // --- 标签页按钮 ---
            GUILayout.BeginArea(new Rect(25, 45, 440, 30));
            GUILayout.BeginHorizontal();
            for (int i = 0; i < _tabNames.Length; i++)
            {
                if (GUILayout.Toggle(_currentTab == i, _tabNames[i], "Button", GUILayout.Width(100)))
                {
                    _currentTab = i;
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // --- 根据当前标签页显示不同内容 ---
            _scrollPosition = GUI.BeginScrollView(
                new Rect(25, 80, 440, 490),
                _scrollPosition,
                new Rect(0, 0, 420, _currentTab == 0 ? 1200 : 600) // 根据页面设置不同高度
            );

            switch (_currentTab)
            {
                case 0:
                    DrawSpawnItemTab();
                    break;
                case 1:
                    DrawTeleportTab();
                    break;
                case 2:
                    DrawOtherTab();
                    break;
                case 3:
                    DrawMultiPlayerRoomsTab();
                    break;
            }

            GUI.EndScrollView();

            // 关闭按钮
            if (GUI.Button(new Rect(25, 575, 440, 25), "关闭菜单 (或按快捷键)"))
            {
                _menuVisible = false;
            }
        }

        // ==================== 刷物品页 ====================
        private void DrawSpawnItemTab()
        {
            GUILayout.BeginVertical(GUILayout.Width(420));

            // 玩家选择区
            GUILayout.BeginVertical("box");
            GUILayout.Label("=== 选择目标玩家 ===", GUILayout.Height(20));
            GUILayout.Space(5);

            foreach (var playerObj in _playerObjects)
            {
                bool isSelected = (playerObj == _selectedPlayerObject);
                //string label = $"{playerObj.name}";
                var label = GetPlayerName(playerObj);

                if (GUILayout.Toggle(isSelected, label))
                {
                    _selectedPlayerObject = playerObj;
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(15);

            // 刷新方式
            GUILayout.BeginVertical();
            GUILayout.Label("=== 选择刷新方式 ===", GUILayout.Height(20));

            for (int i = 0; i < _spawnMethodNames.Length; i++)
            {
                if (GUILayout.Toggle(_spawnMethodSelected == i, _spawnMethodNames[i]))
                {
                    _spawnMethodSelected = i;
                }
            }

            GUILayout.EndVertical();

            GUILayout.Space(15);

            // 物品选择区
            GUILayout.BeginVertical("box");
            GUILayout.Label("=== 选择物品 ===", GUILayout.Height(20));
            GUILayout.Space(5);

            // 搜索框
            GUILayout.BeginHorizontal();
            GUILayout.Label("搜索:", GUILayout.Width(40));
            _searchItemString = GUILayout.TextField(_searchItemString);
            if (GUILayout.Button("清空", GUILayout.Width(60)))
            {
                _searchItemString = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // 物品网格（每行3个按钮）
            var filteredItems = _availableItems
                .Where(item => item.ToLower().Contains(_searchItemString.ToLower()))
                .ToList();

            int itemsPerRow = 3;
            for (int i = 0; i < filteredItems.Count; i += itemsPerRow)
            {
                GUILayout.BeginHorizontal();
                for (int j = 0; j < itemsPerRow && i + j < filteredItems.Count; j++)
                {
                    string itemName = filteredItems[i + j];
                    if (GUILayout.Button(itemName, GUILayout.Height(40), GUILayout.Width(130)))
                    {
                        SpawnItemForSelectedPlayer(itemName);
                    }
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(5);
            }

            // 显示结果数
            GUILayout.Label($"找到 {filteredItems.Count} 个物品", GUILayout.Height(20));
            GUILayout.EndVertical();

            GUILayout.EndVertical();
        }

        // ==================== 传送页 ====================
        private void DrawTeleportTab()
        {
            GUILayout.BeginVertical(GUILayout.Width(420));

            // 被传送玩家选择
            GUILayout.BeginVertical("box");
            GUILayout.Label("=== 选择要传送的玩家 ===", GUILayout.Height(20));
            GUILayout.Space(5);

            foreach (var playerObj in _playerObjects)
            {
                bool isSelected = (playerObj == _playerToTeleport);
                string label = $"→ {GetPlayerName(playerObj)}";
                if (GUILayout.Toggle(isSelected, label))
                {
                    _playerToTeleport = playerObj;
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(15);

            // 目标玩家选择
            GUILayout.BeginVertical("box");
            GUILayout.Label("=== 选择传送目的地（目标玩家） ===", GUILayout.Height(20));
            GUILayout.Space(5);

            foreach (var playerObj in _playerObjects)
            {
                bool isSelected = (playerObj == _teleportDestinationPlayer);
                string label = $"Ⓣ {playerObj.name}";
                if (GUILayout.Toggle(isSelected, label))
                {
                    _teleportDestinationPlayer = playerObj;
                }
            }
            GUILayout.EndVertical();

            GUILayout.Space(15);

            // 传送控制区
            GUILayout.BeginVertical("box");
            GUILayout.Label("=== 传送设置 ===", GUILayout.Height(20));
            GUILayout.Space(10);

            // 垂直偏移
            GUILayout.BeginHorizontal();
            GUILayout.Label($"垂直偏移: {_verticalOffset:F2}m", GUILayout.Width(120));
            _verticalOffset = GUILayout.HorizontalSlider(_verticalOffset, 0f, 3f);
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // 状态显示
            GUILayout.Label($"当前选择: {(_playerToTeleport?.name ?? "无")} → {(_teleportDestinationPlayer?.name ?? "无")}");

            GUILayout.Space(15);

            // 控制按钮
            GUILayout.BeginHorizontal();

            // 启用条件：两个玩家都已选择且不是同一个
            GUI.enabled = (_playerToTeleport != null && _teleportDestinationPlayer != null &&
                          _playerToTeleport != _teleportDestinationPlayer);

            if (GUILayout.Button("执行传送", GUILayout.Height(35)))
            {
                ExecuteTeleport();
            }

            GUI.enabled = true; // 恢复UI状态

            if (GUILayout.Button("互换选择", GUILayout.Width(80)))
            {
                var temp = _playerToTeleport;
                _playerToTeleport = _teleportDestinationPlayer;
                _teleportDestinationPlayer = temp;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // 快捷按钮
            if (GUILayout.Button("选择自己为目标（主摄像机所在玩家）"))
            {
                if (Camera.main != null)
                {
                    var localPlayer = Camera.main.transform.root?.gameObject;
                    if (localPlayer != null)
                    {
                        _teleportDestinationPlayer = localPlayer;
                    }
                }
            }

            GUILayout.EndVertical();

            GUILayout.EndVertical();
        }

        // ==================== 其他页 ====================
        private void DrawOtherTab()
        {
            GUILayout.BeginVertical(GUILayout.Width(420));
            if (GUILayout.Button("Invite somebody", GUILayout.Height(40), GUILayout.Width(130)))
            {
                InviteSombody();
            }
            GUILayout.EndVertical();
        }

        // ==================== 多人房间页 ====================
        private void DrawMultiPlayerRoomsTab()
        {
            // TODO: 懒得写
            if (true)
            {
                GUILayout.Label("未实现");
                return;
            }

            GUILayout.BeginVertical("box");

            // 开关
            _overrideRoomSettings = GUILayout.Toggle(_overrideRoomSettings, "启用房间设置覆盖");

            if (_overrideRoomSettings)
            {
                GUILayout.Space(10);

                // 最大玩家数滑块
                GUILayout.Label($"最大玩家数: {_maxPlayer}");
                var _maxPlayerStr = GUILayout.TextField(_maxPlayer.ToString());

                if (!string.IsNullOrEmpty(_maxPlayerStr) && int.TryParse(_maxPlayerStr, out int maxPlayer))
                {
                    _maxPlayer = maxPlayer;
                }
                else
                {
                    _maxPlayer = 5;
                    Log.LogWarning("Could not parse maxPlayer to Integer. Default to set 5.");
                }

                GUILayout.Space(10);

                // 房间类型选择（单选组）
                GUILayout.Label("房间类型:");
                string[] lobbyTypeOptions = {
                    "公开 Public",
                    "私人 Private",
                    "仅好友 FriendOnly"
                };

                GUILayout.BeginVertical("box");

                int newSelection = _lobbyType;
                for (int i = 0; i < lobbyTypeOptions.Length; i++)
                {
                    bool isSelected = GUILayout.Toggle(i == _lobbyType, lobbyTypeOptions[i]);
                    if (isSelected && i != _lobbyType) newSelection = i;
                }
                if (newSelection != _lobbyType) _lobbyType = newSelection;

                GUILayout.EndVertical();

                GUILayout.Space(10);

                // 状态显示
                GUI.enabled = false;
                GUILayout.TextField($"Next Room Will be with MaxPlayer: {_maxPlayer} player and type is {lobbyTypeOptions[_lobbyType].ToString()} ");
                GUI.enabled = true;
            }

            GUILayout.EndVertical();
        }

        #endregion

        private void SpawnItemForSelectedPlayer(string itemId, float usage = 0)
        {
            if (_selectedPlayerObject == null)
            {
                Log.LogWarning("Selected Player is null！");
                return;
            }

            var inventory = _selectedPlayerObject.GetComponent<PlayerInventory>(); // 或 NetworkInventory
            if (inventory == null)
            {
                Log.LogError($"选中的玩家对象上没有找到库存组件！");
                return;
            }

            // 调用服务器方法
            try
            {
                // var itemDataArray = CreateItemDataArray("", usage);
                // inventory.ServerAddItem(itemId, itemDataArray);

                if (_spawnMethodNames[_spawnMethodSelected] == "Inventory")
                    inventory.ServerAddItem(itemId);
                else
                    inventory.CmdSpawnItem(itemId);

                Log.LogInfo($"Add Item [{itemId}] to [{_selectedPlayerObject.name}]");
            }
            catch (Exception e)
            {
                Log.LogError($"添加物品失败: {e}");
            }
        }

        private void ExecuteTeleport()
        {
            if (_playerToTeleport == null || _teleportDestinationPlayer == null)
            {
                Log.LogWarning("传送失败：请先完整选择两个不同的玩家。");
                return;
            }
            if (_playerToTeleport == _teleportDestinationPlayer)
            {
                Log.LogWarning("传送失败：不能将玩家传送到自己。");
                return;
            }

            try
            {
                // 获取玩家的Controller组件
                BasePlayerController controllerToMove = _playerToTeleport.GetComponent<PlayerController>();
                // 如果上面没找到，尝试基类
                if (controllerToMove == null) controllerToMove = _playerToTeleport.GetComponent<BasePlayerController>();

                if (controllerToMove == null)
                {
                    Log.LogError($"无法在被传送的玩家对象上找到 Controller 组件！");
                    return;
                }

                // 计算目标位置
                Vector3 destinationPos = _teleportDestinationPlayer.transform.position;
                destinationPos.y += _verticalOffset; // 应用垂直偏移，避免模型重叠

                // 获取当前旋转（保持不变）或计算朝向目标的新旋转
                Quaternion destinationRot = controllerToMove.transform.rotation;
                // 可选：让被传送玩家面向目标玩家
                // destinationRot = Quaternion.LookRotation(_teleportDestinationPlayer.transform.position - _playerToTeleport.transform.position);

                // 调用Teleport方法
                controllerToMove.Teleport(destinationPos, destinationRot);

                Log.LogInfo($"Teleport player [{_playerToTeleport.name}] to player [{_teleportDestinationPlayer.name}]: (Y轴+{_verticalOffset:F2})。");
            }
            catch (Exception e)
            {
                Log.LogError($"Exception when teleport: {e}");
            }
        }

        private void InviteSombody()
        {
            var inviteBtn = GameObject.Find("Canvas/PauseMenu/Options/InviteBtn");
            if (inviteBtn == null) GameObject.Find("==UI/PauseMenu/Options/InviteBtn");
            if (inviteBtn == null)
            {
                Log.LogWarning("Invite Button is null！");
                return;
            }

            var btnComponent = inviteBtn.GetComponent<UnityEngine.UI.Button>();
            if (btnComponent == null)
            {
                Log.LogWarning("Invite Button Component is null！");
                return;
            }

            btnComponent.onClick.Invoke();
            Log.LogMessage("Try to invite somebody.");
        }

        [HarmonyPrefix]
        private static void CreateGameRoom_Prefix(ref GameMatchInfo __0, ref int __1, ref ELobbyType __2)
        {
            Log.LogInfo("CreateGameRoom Patch Prefix");
            if (Instance != null && Instance._overrideRoomSettings)
            {
                __1 = Instance._maxPlayer;

                switch (Instance._lobbyType)
                {
                    case 0:
                        __2 = ELobbyType.k_ELobbyTypePublic;
                        break;
                    case 1:
                        __2 = ELobbyType.k_ELobbyTypePrivate;
                        break;
                    case 2:
                        __2 = ELobbyType.k_ELobbyTypeFriendsOnly;
                        break;

                }
                Log.LogMessage($"Override room setting with MaxPlayer: {__1}, LobbyType: {__2.ToString()}");
            }
        }

        private static string GetPlayerName(GameObject playerObj)
        {
            NetworkPlayerInfo playerInfo = playerObj.GetComponent<NetworkPlayerInfo>();
            string label = playerInfo != null ? playerInfo.m_PlayerName : playerObj.name;
            var netId = playerObj.GetComponent<Mirror.NetworkIdentity>();
            if (netId != null) label += $" [{(netId.isOwned ? "本地" : "远程")}]";

            return label;
        }
    }
}
