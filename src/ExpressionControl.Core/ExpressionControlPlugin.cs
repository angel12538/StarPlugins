using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
[assembly: System.Reflection.AssemblyFileVersion(ExpressionControl.ExpressionControlPlugin.Version)]
namespace ExpressionControl
{
	[BepInDependency(KKAPI.KoikatuAPI.GUID)]
	[BepInProcess(KKAPI.KoikatuAPI.StudioProcessName)]
	[BepInProcess(KKAPI.KoikatuAPI.GameProcessName)]
#if KK
	[BepInProcess(KKAPI.KoikatuAPI.GameProcessNameSteam)]
#endif
	[BepInPlugin(GUID, Name, Version)]
	/// <info>
	/// Plugin structure thanks to Keelhauled
	/// </info>
	public class ExpressionControlPlugin : BaseUnityPlugin
	{
		public const string GUID = "ExpressionControl";
		public const string Version = "0.3.0." + BuildNumber.Version;
		public const string Name = GUID;

		public static ManualLogSource logger;
		public static ConfigEntry<bool> JumpToSelected { get; private set; }
		public static ConfigEntry<KeyboardShortcut> BtnToggleUI { get; private set; }
		
		public void Start()
		{
			logger = Logger;

			SceneManager.sceneLoaded += new UnityAction<Scene, LoadSceneMode>(this.OnSceneLoad);
			ExpressionControlPlugin.goMain = new GameObject(ExpressionControlPlugin.Name);
			ExpressionControlPlugin.inst = ExpressionControlPlugin.goMain.AddComponent<ExpressionControl>();
			ExpressionControlPlugin.hotkey = ExpressionControlPlugin.goMain.AddComponent<ShortCutKeyMgr>();
			UnityEngine.Object.DontDestroyOnLoad(ExpressionControlPlugin.goMain);
			Harmony.CreateAndPatchAll(typeof(Hooks), null);

			BtnToggleUI = Config.Bind("General", "UI Toggle Button", new KeyboardShortcut(KeyCode.L));
			JumpToSelected = Config.Bind("General", "Always select char", true, new ConfigDescription("Always sync the UI to the character when you select one in the workspace."));
		}
		public void OnSceneLoad(Scene scene, LoadSceneMode mode)
		{
			ExpressionControlPlugin.inst.ReStart();
		}
		private static GameObject goMain;
		internal static ExpressionControl inst;
		internal static ShortCutKeyMgr hotkey;

		public static void Log(object what)
		{
			if (logger == null) return;
			logger.Log(LogLevel.Info, what);
		}
	}
}