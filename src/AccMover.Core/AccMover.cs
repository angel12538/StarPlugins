using static AccMover.HookPatch;
using UniRx;
using TMPro;
using System;
using BepInEx;
using ChaCustom;
using HarmonyLib;
using System.Linq;
using UnityEngine;
using System.Text;
using UnityEngine.UI;
using KKAPI.Utilities;
using System.Collections;
using BepInEx.Configuration;
using UnityEngine.EventSystems;
using KK_Plugins.MaterialEditor;
using System.Collections.Generic;


[assembly: System.Reflection.AssemblyFileVersion(AccMover.AccMover.Version)]

namespace AccMover {
    [BepInDependency(KKAPI.KoikatuAPI.GUID)]
    [BepInDependency(ObjImport.ObjImport.GUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(MaterialEditorPlugin.PluginGUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(DynamicBoneDistributionEditor.DBDE.GUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(KK_Plugins.MoreOutfits.Plugin.PluginGUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInProcess(KKAPI.KoikatuAPI.GameProcessName)]
#if KK
    [BepInProcess(KKAPI.KoikatuAPI.GameProcessNameSteam)]
#endif
    [BepInPlugin(GUID, "Acc Mover", Version)]
    /// <info>
    /// Plugin structure thanks to Keelhauled
    /// </info>
    public class AccMover : BaseUnityPlugin {
        public const string GUID = "starstorm.accmover";
        public const string Version = "1.3.0." + BuildNumber.Version;

        public static AccMover Instance { get; private set; }

        public static ConfigEntry<bool> IsDebug { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc1ShowAxis { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc1Translate { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc1Rotate { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc2ShowAxis { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc2Translate { get; private set; }
        public static ConfigEntry<KeyboardShortcut> KeyAcc2Rotate { get; private set; }

        internal static CustomChangeMainMenu _customChangeMainMenu;
        internal static CvsAccessoryChange _cvsAccessoryChange;
        internal static CvsAccessoryCopy _cvsAccessoryCopy;
        internal static CvsClothesCopy _cvsClothesCopy;

        internal static HashSet<int> selectedCopyMove = new HashSet<int> { 0 };
        internal static HashSet<int> selectedTransform = new HashSet<int> { 1 };
        internal static bool preserveTransforms = false;

        private static int prevAccLength = 0;
        internal static bool moving = false;

        private void Awake() {
            var asd = (int) AccessTools.Field(typeof(CvsAccessoryChange), "selDst").GetValue(new CvsAccessoryChange());
            Instance = this;

            IsDebug = Config.Bind("General", "Debug", false, new ConfigDescription("Log debug messages", null, new ConfigurationManagerAttributes { IsAdvanced = true }));

            KeyAcc1ShowAxis = Config.Bind("Hotkeys", "Toggle Primary Acc Transform Axis", new KeyboardShortcut(KeyCode.Q), new ConfigDescription("Toggle the manual transform gizmo used to move accessories in 3D space"));
            KeyAcc1Translate = Config.Bind("Hotkeys", "Activate Primary Axis Translation", new KeyboardShortcut(KeyCode.W), new ConfigDescription("Switch the primary accessory gizmo to translation mode"));
            KeyAcc1Rotate = Config.Bind("Hotkeys", "Activate Primary Axis Rotation", new KeyboardShortcut(KeyCode.E), new ConfigDescription("Switch the primary accessory gizmo to rotation mode"));
            KeyAcc2ShowAxis = Config.Bind("Hotkeys", "Toggle Secondary Acc Transform Axis", new KeyboardShortcut(KeyCode.Q, KeyCode.LeftShift), new ConfigDescription("Toggle the manual transform gizmo used to move secondary accessories in 3D space"));
            KeyAcc2Translate = Config.Bind("Hotkeys", "Activate Secondary Axis Translation", new KeyboardShortcut(KeyCode.W, KeyCode.LeftShift), new ConfigDescription("Switch the secondary accessory gizmo to translation mode"));
            KeyAcc2Rotate = Config.Bind("Hotkeys", "Activate Secondary Axis Rotation", new KeyboardShortcut(KeyCode.E, KeyCode.LeftShift), new ConfigDescription("Switch the secondary accessory gizmo to rotation mode"));

            KKAPI.Maker.MakerAPI.MakerStartedLoading += (x, y) => { Setup(); };

            HookPatch.Init();

            if (IsDebug.Value) Log("Awoken!");
        }

        private void Update() {
            if (_cvsAccessoryChange != null && _cvsAccessoryChange.tglDstKind.Length != prevAccLength) {
                prevAccLength = _cvsAccessoryChange.tglDstKind.Length;
                selectedCopyMove.Clear();
                selectedCopyMove.Add(_cvsAccessoryChange.selSrc);
            }

            // Hotkeys
            if (
                KKAPI.Maker.MakerAPI.InsideMaker &&
                _customChangeMainMenu != null &&
                _customChangeMainMenu.transform.Find("tglAccessories").GetComponent<Toggle>().isOn
            ) {
                int nowSlot = HookPatch.Hooks.CustomBase.selectSlot;
                CvsAccessory currAcc = _customChangeMainMenu.ccAcsMenu.cvsAccessory[nowSlot];
                if (currAcc != null && currAcc.accessory.parts[nowSlot].type != 120) {
                    if (KeyAcc1ShowAxis.Value.IsDown()) {
                        currAcc.tglDrawController01.isOn = !currAcc.tglDrawController01.isOn;
                    }
                    if (KeyAcc1Translate.Value.IsDown()) {
                        currAcc.tglControllerType01[0].isOn = true;
                    }
                    if (KeyAcc1Rotate.Value.IsDown()) {
                        currAcc.tglControllerType01[1].isOn = true;
                    }
                    if (KeyAcc2ShowAxis.Value.IsDown()) {
                        currAcc.tglDrawController02.isOn = !currAcc.tglDrawController02.isOn;
                    }
                    if (KeyAcc2Translate.Value.IsDown()) {
                        currAcc.tglControllerType02[0].isOn = true;
                    }
                    if (KeyAcc2Rotate.Value.IsDown()) {
                        currAcc.tglControllerType02[1].isOn = true;
                    }
                }
            }
        }

        private void Setup() {
            // Reset selections
            selectedCopyMove.Clear();
            selectedCopyMove.Add(0);
            selectedTransform.Clear();
            selectedTransform.Add(1);

            // Get root
            var accRoot = GameObject.Find("04_AccessoryTop");

            // Setup variables
            selectedCopyMove = new HashSet<int> { 0 };
            _customChangeMainMenu = Singleton<CustomChangeMainMenu>.Instance;
            _cvsAccessoryChange = accRoot.GetComponentInChildren<CvsAccessoryChange>(true);
            _cvsAccessoryCopy = accRoot.GetComponentInChildren<CvsAccessoryCopy>(true);
            _cvsClothesCopy = accRoot.transform.parent.GetComponentInChildren<CvsClothesCopy>(true);

            // Setup selector components
            foreach (var toggle in _cvsAccessoryChange.tglSrcKind) {
                toggle.transform.GetChild(0).gameObject.AddComponent<SelectorAccMove>();
            }
            foreach (var text in Singleton<CustomAcsChangeSlot>.Instance.textSlotNames) {
                text.transform.parent.parent.gameObject.AddComponent<SelectorAccTransform>();
            }

            // Setup transfer UI buttons
            {
                GameObject originalButton = accRoot.transform.Find("tglChange/ChangeTop/rect/btnCopySlot").gameObject;
                var originalTf = originalButton.GetComponent<RectTransform>();
                float width = (originalTf.sizeDelta.x - 14) / 3;

                GameObject copy = Instantiate(originalButton, originalButton.transform.parent);
                DestroyImmediate(copy.GetComponent<Button>());
                copy.GetComponentInChildren<TextMeshProUGUI>().text = "Copy";
                var copyTf = copy.GetComponent<RectTransform>();
                copyTf.sizeDelta = new Vector2(width, copyTf.sizeDelta.y);
                GameObject move = Instantiate(copy, copy.transform.parent);
                move.GetComponentInChildren<TextMeshProUGUI>().text = "Move";
                var moveTf = move.GetComponent<RectTransform>();
                moveTf.localPosition = new Vector3(moveTf.localPosition.x + width + 7, moveTf.localPosition.y, 0);
                GameObject compact = Instantiate(copy, copy.transform.parent);
                compact.GetComponentInChildren<TextMeshProUGUI>().text = "Compact";
                var compactTf = compact.GetComponent<RectTransform>();
                compactTf.localPosition = new Vector3(compactTf.localPosition.x + 2 * (width + 7), compactTf.localPosition.y, 0);
                originalButton.SetActive(false);

                var btnCopy = copy.AddComponent<Button>();
                btnCopy.onClick.AddListener(() => { moving = false; DoTransfer(); });
                var btnMove = move.AddComponent<Button>();
                btnMove.onClick.AddListener(() => { moving = true; DoTransfer(); });
                var btnCompact = compact.AddComponent<Button>();
                btnCompact.onClick.AddListener(() => { moving = true; DoCompact(); });
            }

            // Setup selector compatibility for Copy and Transfer tabs
            {
                var tglCopy = _cvsAccessoryCopy.transform.parent.GetComponent<Toggle>();
                var tglTransfer = _cvsAccessoryChange.transform.parent.GetComponent<Toggle>();

                tglCopy.onValueChanged.AddListener(active => SelectorAccTransform.IsCopy = active);
                tglTransfer.onValueChanged.AddListener(active => SelectorAccTransform.IsTransfer = active);
            }

            MultiSelectDropdown accsMsd;
            MultiSelectDropdown clothMsd;

            // Setup copy dropdown
            { // Accs
                var ddDst = _cvsAccessoryCopy.ddCoordeType[0];
                accsMsd = SetupMultiDropdown(ddDst);
                var allOpt = new TMP_Dropdown.OptionData("All");
                ddDst.options.Add(allOpt);
                var tglCopy = _cvsAccessoryCopy.transform.parent.GetComponent<Toggle>();
                tglCopy.onValueChanged.AddListener(FixAllOption);
                var tglAccs = accRoot.transform.parent.parent.Find("CvsMainMenu/BaseTop/tglAccessories").GetComponent<Toggle>();
                tglAccs.onValueChanged.AddListener(FixAllOption);
                tglAccs.onValueChanged.AddListener((x) => {
                    selectedTransform.Clear();
                    selectedTransform.Add(Singleton<CustomBase>.Instance.selectSlot + 1);
                });

                void FixAllOption(bool active) {
                    if (active && ddDst.options.IndexOf(allOpt) != ddDst.options.Count - 1) {
                        ddDst.options.Remove(allOpt);
                        ddDst.options.Add(allOpt);
                    }
                }
            }
            { // Clothes
                var ddDst = _cvsClothesCopy.ddCoordeType[0];
                clothMsd = SetupMultiDropdown(ddDst);
                var allOpt = new TMP_Dropdown.OptionData("All");
                ddDst.options.Add(allOpt);
                var tglCopy = _cvsClothesCopy.transform.parent.GetComponent<Toggle>();
                tglCopy.onValueChanged.AddListener(FixAllOption);
                var tglClothes = accRoot.transform.parent.parent.Find("CvsMainMenu/BaseTop/tglCoordinate").GetComponent<Toggle>();
                tglClothes.onValueChanged.AddListener(FixAllOption);

                void FixAllOption(bool active) {
                    if (active && ddDst.options.IndexOf(allOpt) != ddDst.options.Count - 1) {
                        ddDst.options.Remove(allOpt);
                        ddDst.options.Add(allOpt);
                    }
                }
            }

            // Setup copy button
            { // Accs
                var btnCopyGO = _cvsAccessoryCopy.btnCopy.gameObject;
                DestroyImmediate(_cvsAccessoryCopy.btnCopy);
                _cvsAccessoryCopy.btnCopy = btnCopyGO.AddComponent<Button>();
                _cvsAccessoryCopy.btnCopy.onClick.AddListener(() => {
                    StartCoroutine(DoCopy(accsMsd.selected));
                });

                Observable.EveryUpdate().Subscribe<long>((Action<long>)(_ => { 
                    var srcType = _cvsAccessoryCopy.ddCoordeType[1].value;
                    _cvsAccessoryCopy.btnCopy.interactable = accsMsd.selected.Count >= 2 || accsMsd.selected.Count == 1 && !accsMsd.selected.Contains(srcType);
                })).AddTo<IDisposable>(_cvsAccessoryCopy.btnCopy);

                IEnumerator DoCopy( HashSet<int> dsts ){
                    var ddSrc = _cvsAccessoryCopy.ddCoordeType[1];
                    var ddDst = _cvsAccessoryCopy.ddCoordeType[0];
                    int orgDst = ddDst.value;
                    string orgCaption = accsMsd.captionText;
                    HookPatch.Hooks.disableTransferFuncs = true;
                    MultiDropdownHooks.disableHooks = true;
                    foreach ( var dst in dsts ){
                        if (dst == ddSrc.value || dst == ddDst.options.Count - 1 ) continue;
                        ddDst.value = dst;
                        _cvsAccessoryCopy.CopyAcs();
                        yield return null;
                    }
                    ddDst.value = ddSrc.value;
                    HookPatch.Hooks.disableTransferFuncs = false;
                    _cvsAccessoryCopy.chaCtrl.ChangeCoordinateType(true);
                    _cvsAccessoryCopy.chaCtrl.Reload(false, true, true, true);
                    _cvsAccessoryCopy.CalculateUI();
                    ddDst.value = orgDst;
                    MultiDropdownHooks.disableHooks = false;
                    accsMsd.captionText = orgCaption;
                }
            }
            { // Clothes
                var btnCopyGO = _cvsClothesCopy.btnCopy.gameObject;
                DestroyImmediate(_cvsClothesCopy.btnCopy);
                _cvsClothesCopy.btnCopy = btnCopyGO.AddComponent<Button>();
                _cvsClothesCopy.btnCopy.onClick.AddListener(() => {
                    StartCoroutine(DoCopy(clothMsd.selected));
                });

                Observable.EveryUpdate().Subscribe<long>((Action<long>)(_ => {
                    var srcType = _cvsClothesCopy.ddCoordeType[1].value;
                    _cvsClothesCopy.btnCopy.interactable = clothMsd.selected.Count >= 2 || clothMsd.selected.Count == 1 && !clothMsd.selected.Contains(srcType);
                })).AddTo<IDisposable>(_cvsClothesCopy.btnCopy);

                IEnumerator DoCopy(HashSet<int> dsts){
                    var ddSrc = _cvsClothesCopy.ddCoordeType[1];
                    var ddDst = _cvsClothesCopy.ddCoordeType[0];
                    int orgDst = ddDst.value;
                    string orgCaption = clothMsd.captionText;
                    HookPatch.Hooks.disableTransferFuncs = true;
                    MultiDropdownHooks.disableHooks = true;
                    foreach (var dst in dsts){
                        if (dst == ddSrc.value || dst == ddDst.options.Count - 1) continue;
                        ddDst.value = dst;
                        _cvsClothesCopy.CopyClothes();
                        yield return null;
                    }
                    ddDst.value = ddSrc.value;
                    HookPatch.Hooks.disableTransferFuncs = false;
                    _cvsClothesCopy.chaCtrl.ChangeCoordinateType(true);
                    _cvsClothesCopy.chaCtrl.Reload(false, true, true, true);
                    _cvsClothesCopy.CalculateUI();
                    ddDst.value = orgDst;
                    MultiDropdownHooks.disableHooks = false;
                    clothMsd.captionText = orgCaption;
                }
            }

            // Setup preserve toggles
            {
                var customAcsChangeSlot = Singleton<CustomAcsChangeSlot>.Instance;
                for (int i = 0; i < customAcsChangeSlot.cvsAccessory.Length; i++) {
                    var acc = customAcsChangeSlot.cvsAccessory[i];
                    Transform tfResetCol = acc.transform.Find("Scroll View/Viewport/Content/tglResetColor");
                    Transform tfPreserveTf = Instantiate(tfResetCol, tfResetCol.parent);
                    tfPreserveTf.SetSiblingIndex(2);
                    tfPreserveTf.name = "tglPreserveTransform";
                    tfPreserveTf.GetComponentInChildren<TextMeshProUGUI>().text = "Preserve transform when changing parent";
                    tfPreserveTf.GetComponentInChildren<Toggle>().onValueChanged.AddListener((newVal) => {
                        preserveTransforms = newVal;
                    });
                }

#pragma warning disable CS0612
                KKAPI.Maker.AccessoriesApi.MakerAccSlotAdded += (x, y) => {
                    y.CvsAccessory.transform.Find("Scroll View/Viewport/Content/tglPreserveTransform")
                    .GetComponentInChildren<Toggle>().onValueChanged.AddListener((newVal) => {
                        preserveTransforms = newVal;
                    });
                };
#pragma warning restore CS0612
            }
        }

        private MultiSelectDropdown SetupMultiDropdown( TMP_Dropdown dropdown )
        {
            foreach (var component in dropdown.GetComponents<UnityEngine.Component>())
                if (component.GetType().Name.Contains("MultiSelectDropdown"))
                    DestroyImmediate(component);

            var msd = dropdown.gameObject.AddComponent<MultiSelectDropdown>();

            var templateItem = dropdown.transform.Find("Template/Viewport/Content/Item");
            foreach (var image in templateItem.GetComponentsInChildren<Image>())
                image.raycastTarget = true;

            var toggleGObj = GameObject.Find("CustomScene/CustomRoot/FrontUIGroup/CustomUIGroup/CvsMenuTree/00_FaceTop/tglMouth/MouthTop/tglCanine");
            var copyToggleGObj = Instantiate(toggleGObj, templateItem);
            DestroyImmediate(copyToggleGObj.GetComponent<LayoutElement>());
            DestroyImmediate(copyToggleGObj.transform.Find("imgTglCol/textTgl").gameObject);

            var toggle = copyToggleGObj.GetComponentInChildren<Toggle>();

            toggle.gameObject.AddComponent<MultiSelectDropdownToggle>();
            toggle.image.raycastTarget = true;
            toggle.graphic.raycastTarget = true;
            RectTransform toggleRect = (RectTransform)copyToggleGObj.transform;
            RectTransform brother = (RectTransform)templateItem.transform.GetChild(0);
            toggleRect.anchorMin = new Vector2(0.92f, 0.0f);
            toggleRect.anchorMax = new Vector2(1.0f, 1.0f);
            toggleRect.offsetMin = new Vector2(-25.0f, -5.0f);
            toggleRect.offsetMax = new Vector2(-10.0f, 5.0f);

            return msd;
        }

        private static void DoCompact() {
            selectedCopyMove.Clear();
            int bufferedDst = _cvsAccessoryChange.selDst;
            _cvsAccessoryChange.selDst = 0;
            var accNum = _cvsAccessoryChange.tglDstKind.Where(x => x.isActiveAndEnabled).Count();
            for (int i = 0; i < accNum; i++) {
                if (_cvsAccessoryChange.chaCtrl.infoAccessory[i] != null) {
                    selectedCopyMove.Add(i);
                }
            }
            DoTransfer();
            _cvsAccessoryChange.selSrc = 0;
            _cvsAccessoryChange.selDst = bufferedDst;
            selectedCopyMove.Clear();
            selectedCopyMove.Add(0);
        }

        private static void DoTransfer() {
            // Prepare
            var accNum = _cvsAccessoryChange.tglDstKind.Where(x => x.isActiveAndEnabled).Count();
            if (accNum < _cvsAccessoryChange.selDst + selectedCopyMove.Count) {
                Instance.Log("[AccMover] Not enough space to copy/move, please add more slots!", 5);
                return;
            }
            HookPatch.Conditionals.savedA12MoveParentage.Clear();
            // Setup support variables for slot movement
            var dicMovement = new Dictionary<int, int>();
            var movements = new HashSet<KeyValuePair<int, int>>();
            var safeSlots = new HashSet<int>();
            int next = _cvsAccessoryChange.selDst;
            for (int idx = 0; idx < accNum; idx++) {
                if (selectedCopyMove.Contains(idx)) {
                    if (idx != next) {
                        dicMovement[idx] = next;
                        movements.Add(new KeyValuePair<int, int>(idx, next));
                    }
                    next++;
                } else {
                    if (idx >= _cvsAccessoryChange.selDst && idx < _cvsAccessoryChange.selDst + selectedCopyMove.Count) safeSlots.Add(idx);
                }
            }
            // Check if there's nothing to do
            if (dicMovement.Count == 0) {
                Instance.Log("[AccMover] Nothing to do!", 5);
                return;
            }
            // Prepare data for handling after accessory copy / movement
            foreach (int i in dicMovement.Keys) {
                if (HookPatch.Conditionals.A12) HookPatch.Conditionals.HandleA12Before(i, dicMovement, moving);
            }
            // Disable heavy functions when copying
            HookPatch.Hooks.disableTransferFuncs = true;
            HookPatch.Conditionals.ObjImpHooks.objImpUpdated = false;
            // Copy accessories
            bool copied = false;
            int bufferedSrc = _cvsAccessoryChange.selSrc;
            int bufferedDst = _cvsAccessoryChange.selDst;

            while (movements.Count > 0) {
                // Select next movement
                var available = movements.Where(x => safeSlots.Contains(x.Value) && !safeSlots.Contains(x.Key)).ToList();
                if (available.Count == 0) {
                    available = movements.Where(x => safeSlots.Contains(x.Value)).ToList();
                }
                available.Sort((kvp1, kvp2) => kvp2.Value - kvp1.Value);
                var kvp = available[0];
                if (kvp.Key == kvp.Value) continue;
                movements.Remove(kvp);
                if ((kvp.Key < bufferedDst + selectedCopyMove.Count) && !safeSlots.Contains(kvp.Key)) safeSlots.Add(kvp.Key);

                // Perform movement
                if (_cvsAccessoryChange.chaCtrl.infoAccessory[kvp.Key] == null) {
                    _cvsAccessoryChange.chaCtrl.ChangeAccessory(kvp.Value, 0, 0, "");
                } else {
                    _cvsAccessoryChange.selSrc = kvp.Key;
                    _cvsAccessoryChange.selDst = kvp.Value;
                    if (HookPatch.Conditionals.ObjImp) HookPatch.Conditionals.HandleObjImportBefore(kvp.Key, kvp.Value, moving);
                    try { // This trycatch courtesy of Preggo+ 7.8 or lower
                        copied = true;
                        _cvsAccessoryChange.CopyAcs();
                    } catch {
                    }
                    if (HookPatch.Conditionals.ObjImp) HookPatch.Conditionals.HandleObjImportAfter(kvp.Value);
                }
            }

            if (HookPatch.Conditionals.ObjImp && !HookPatch.Conditionals.ObjImpHooks.objImpUpdated) {
                HookPatch.Conditionals.ObjImportUpdateMeshes(_cvsAccessoryChange.chaCtrl);
            }
            if (!copied) {
                try {
                    var kvp = dicMovement.ToList()[0];
                    _cvsAccessoryChange.selSrc = kvp.Key;
                    _cvsAccessoryChange.selDst = kvp.Value;
                    _cvsAccessoryChange.CopyAcs();
                } catch {
                }
            }
            _cvsAccessoryChange.selSrc = bufferedSrc;
            _cvsAccessoryChange.selDst = bufferedDst;
            // If moving, remove appropriate accessories
            if (moving) {
                foreach (var idx in dicMovement.Keys.Where(x => !dicMovement.Values.Contains(x))) {
                    _cvsAccessoryChange.chaCtrl.ChangeAccessory(idx, 0, 0, "");
                }
            }
            // Reenable heavy functions
            HookPatch.Hooks.disableTransferFuncs = false;
            // Perform copying post-work
            _cvsAccessoryChange.chaCtrl.AssignCoordinate((ChaFileDefine.CoordinateType)_cvsAccessoryChange.chaCtrl.fileStatus.coordinateType);
            _cvsAccessoryChange.chaCtrl.Reload(false, true, true, true);
            _cvsAccessoryChange.CalculateUI();
            _cvsAccessoryChange.cmpAcsChangeSlot.UpdateSlotNames();
            if (moving) {
                foreach (int i in dicMovement.Keys) {
                    Singleton<CustomBase>.Instance.SetUpdateCvsAccessory(i, true);
                }
            }
            foreach (int i in dicMovement.Values) {
                Singleton<CustomBase>.Instance.SetUpdateCvsAccessory(i, true);
            }
            // Apply prepared data
            foreach (int i in dicMovement.Keys) {
                if (HookPatch.Conditionals.A12) HookPatch.Conditionals.HandleA12After(i, dicMovement);
            }
        }

        /// <summary>
        /// Returns the currently selected accessories in no particular order.
        /// </summary>
        /// <returns></returns>
        public static IEnumerable<KeyValuePair<int, CvsAccessory>> SelectedAccs() {
            var iter = selectedTransform.GetEnumerator();
            while (iter.MoveNext())
                yield return new KeyValuePair<int, CvsAccessory>(
                    iter.Current - 1, _cvsAccessoryChange.cmpAcsChangeSlot.cvsAccessory[iter.Current - 1]);
        }

        internal void Log(object data, int level = 0) {
            switch (level) {
                case 0:
                    Logger.LogInfo(data); return;
                case 1:
                    Logger.LogDebug(data); return;
                case 2:
                    Logger.LogWarning(data); return;
                case 3:
                    Logger.LogError(data); return;
                case 4:
                    Logger.LogFatal(data); return;
                case 5:
                    Logger.LogMessage(data); return;
                default: return;
            }
        }
    }

#if KK || KKS

    class MultiSelectDropdownToggle : UIBehaviour
    {
        public Toggle parent;

        public override void Awake()
        {
            base.Awake();
            parent = GetComponent<Toggle>();
            parent.onValueChanged.AddListener(OnCheck);
        }

        void OnCheck(bool check)
        {
            GetComponentInParent<MultiSelectDropdown>().OnToggle(transform.parent.parent.GetSiblingIndex() - 1, check);
        }
    }

    class MultiSelectDropdown : UIBehaviour
    {
        TMP_Dropdown m_Dropdown;
        public HashSet<int> selected = new HashSet<int>();

        public override void Awake()
        {
            base.Awake();
            m_Dropdown = GetComponent<TMP_Dropdown>();
            selected.Add(m_Dropdown.value);
        }

        public void OnToggle(int index, bool check)
        {
            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();
            int allIndex = toggles.Length - 1;

            if (index == allIndex)
            {
                if (check)
                {
                    for (int i = 0; i < toggles.Length; ++i)
                        selected.Add(i);
                }
                else
                {
                    selected.Clear();
                }
            }
            else
            {
                if (check)
                {
                    selected.Add(index);

                    if (selected.Count == toggles.Length - 1 && !selected.Contains(allIndex))
                        selected.Add(allIndex);
                }
                else
                {
                    selected.Remove(index);
                    selected.Remove(allIndex);
                }
            }

            SyncToggleState();
        }

        public void SyncToggleState()
        {
            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();

            for (int i = 0; i < toggles.Length; ++i)
            {
                toggles[i].parent.Set(selected.Contains(i), false);
            }

            ReflashCaption();
        }

        public void SetOne(int index)
        {
            selected.Clear();

            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();

            if (index == toggles.Length - 1)
            {
                for (int i = 0; i < toggles.Length; ++i)
                    selected.Add(i);
            }
            else
            {
                selected.Add(index);
            }

            SyncToggleState();
        }

        public void SetAll()
        {
            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();

            selected.Clear();
            for (int i = 0; i < toggles.Length; ++i)
                selected.Add(i);

            SyncToggleState();
        }

        public void ReflashCaption()
        {
            if (!m_Dropdown)
                return;

            var items = m_Dropdown.m_Items;

            if (items == null || items.Count <= 0)
                return;

            StringBuilder builder = new StringBuilder();
            int maxLength = 36;

            for (int i = 0; i < items.Count - 1; ++i)
            {
                if (!selected.Contains(i))
                    continue;

                if (builder.Length > 0)
                    builder.Append('/');

                var name = items[i].name;
                builder.Append(name.Substring(name.IndexOf(':') + 1).Trim());

                if (builder.Length >= maxLength)
                    break;
            }

            string joinName = builder.ToString();
            if (builder.Length > maxLength)
            {
                builder.Remove(maxLength, builder.Length - maxLength);
                builder.Append("...");
            }

            m_Dropdown.m_CaptionText.text = builder.ToString();
        }

        public string captionText
        {
            get { return m_Dropdown.m_CaptionText.text; }
            set { m_Dropdown.m_CaptionText.text = value; }
        }
    }
#endif
}
