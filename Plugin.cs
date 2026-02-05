using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FishCat233sITB;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BasePlugin
{
    internal static new ManualLogSource Log;

    public static Plugin Instance;

    public ConfigEntry<Key> ToggleMenu;

    private static void ExceptionHandler(object sender, UnhandledExceptionEventArgs e)
    => Plugin.Log.LogError("\r\n\r\nUnhandled Exception:" + (e.ExceptionObject as Exception).ToString());

    public Plugin()
    {
        // 未定义错误处理，可省略
        AppDomain.CurrentDomain.UnhandledException += ExceptionHandler;
        // 字面意思，可省略
        Application.runInBackground = true;
        Instance = this;
    }

    public override void Load()
    {
        // Plugin startup logic
        Log = base.Log;


        #region 向Ill2Cpp模块注册新的类

        // 为了避免处理编码的问题，日志直接用英文
        Log.LogMessage("Registering C# Types in Il2Cpp");
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<PluginManager>();
        }
        catch
        {
            Log.LogError("FAILED to Register Il2Cpp Type!");
        }

        #endregion

        try
        {
            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);

            #region 通过hook函数来延迟创建 PluginManager
            var originalHandle = AccessTools.Method(typeof(CanvasScaler), "Handle");
            var postHandle = AccessTools.Method(typeof(BootstrapPatch), "Handle");
            harmony.Patch(originalHandle, postfix: new HarmonyMethod(postHandle));
            #endregion

            #region 其他 Harmony Patch
            var originalServerAddItem1 = AccessTools.Method(typeof(NetworkInventory), "ServerAddItem", new Type[] {
            typeof(string)
        });
            var prefixServerAddItem1 = AccessTools.Method(typeof(BootstrapPatch), "ServerAddItemPrefix");

            if (originalServerAddItem1 != null && prefixServerAddItem1 != null)
            {
                harmony.Patch(originalServerAddItem1, prefix: new HarmonyMethod(prefixServerAddItem1));
                Log.LogMessage("Patched ServerAddItem!");
            }
            else
            {
                Log.LogMessage("FAILED to Patch ServerAddItem!");
            }

            var originalServerAddItem2 = AccessTools.Method(typeof(NetworkInventory), "ServerAddItem", new Type[]
            {
                typeof(string),
                typeof(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<InternalItemData>)
            });
            var prefixServerAddItem2 = AccessTools.Method(typeof(BootstrapPatch), "ServerAddItemPrefix2");
            if (originalServerAddItem2 != null && prefixServerAddItem2 != null)
            {
                harmony.Patch(originalServerAddItem2, prefix: new HarmonyMethod(prefixServerAddItem2));
                Log.LogMessage("Patched ServerAddItem2!");
            }
            else
            {
                Log.LogMessage("FAILED to Patch ServerAddItem2!");
            }

            #endregion

        }
        catch
        {
            Log.LogError("FAILED to Apply Hooks's!");
        }

        #region 绑定快捷键
        ToggleMenu = Config.Bind(
            new ConfigDefinition("Settings", "ToggleMenu"),
            Key.Tab,
            new ConfigDescription("Toggle Menu")
            );
        #endregion


        Log.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");
    }

    class BootstrapPatch
    {
        [HarmonyPostfix]
        static void Handle()
        {
            // 检查并创建 PluginManager
            if (PluginManager.Instance == null)
            {
                Plugin.Log.LogMessage("Bootstrapping Trainer...");
                try
                {
                    PluginManager.Create("PluginManager");
                    if (PluginManager.Instance != null)
                    {
                        Plugin.Log.LogMessage("Trainer Bootstrapped!");
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogMessage($"ERROR Bootstrapping Trainer: {e.Message}");
                }
            }
        }

        [HarmonyPrefix]
        static void ServerAddItemPrefix(NetworkInventory __instance, string item)
        {
            Plugin.Log.LogMessage($"ServerAddItemPrefix: {item}");
        }

        [HarmonyPrefix]
        static void ServerAddItemPrefix2(NetworkInventory __instance, string item, InternalItemData[] data)
        {
            Plugin.Log.LogMessage($"ServerAddItemPrefix2: {item}; {data}");
        }
    }
}

public class PluginManager : MonoBehaviour
{
    public static PluginManager Instance { get; private set; }
    public static ManualLogSource Log => Plugin.Log;

    public PluginManager(IntPtr ptr) : base(ptr)
    {
        Instance = this;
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
            Log.LogMessage("Hello World!");
        }
    }
}