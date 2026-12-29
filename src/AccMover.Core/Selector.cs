using TMPro;
using System;
using ChaCustom;
using UnityEngine;
using System.Linq;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

namespace AccMover {
    internal abstract class SelectorBase : MonoBehaviour {
        protected int Slot { get; set; } = 0;
        protected Image Image { get; set; }

        protected int waitFramesFirst = 1;
        protected int waitFramesSecond = 1;

        protected abstract void HandleClick(bool newVal);

        protected abstract void Select();

        protected abstract void Deselect();

        protected IEnumerator UpdateImageColor() {
            for (int i = 0; i < waitFramesFirst; i++) yield return null;
            Image.OnDisable();
            Image.OnEnable();
            for (int i = 0; i < waitFramesSecond; i++) yield return null;
            Image.OnDisable();
            Image.OnEnable();
        }
    }
    
    // Selector for accessory movement between accessory slots
    internal class SelectorAccMove : SelectorBase {
        internal static readonly Dictionary<int, SelectorAccMove> accMoveSelectors = new Dictionary<int, SelectorAccMove>();

        private static Color defCol = Color.clear;
        private static Color inSetCol = Color.clear;
        private static int prevSel = 0;

        private void Start() {
            waitFramesFirst = 5;
            waitFramesSecond = 7;

            if (int.TryParse(transform.parent?.parent?.name.Replace("kind", ""), out int parsedSlot)) {
                Slot = parsedSlot;
                accMoveSelectors[Slot] = this;
            } else {
                throw new EntryPointNotFoundException("Couldn't parse slot number for SelectorAccMove!");
            }

            Image = gameObject.GetComponent<Image>();
            if (defCol == Color.clear) {
                defCol = Image.color;
                inSetCol = defCol;
                inSetCol.a /= 4;
            }

            var tgl = transform.parent.gameObject.GetComponent<Toggle>();
            tgl.onValueChanged.AddListener(HandleClick);

            if (Slot < 20)
                gameObject.transform.parent.parent.GetChild(0).GetChild(0)
                    .GetComponent<TextMeshProUGUI>().text = (Slot + 1).ToString("00");
        }

        private void Update() {
            if (prevSel >= AccMover._cvsAccessoryChange.cmpAcsChangeSlot.cvsAccessory.Length) {
                prevSel = 0;
            }

            if (Image != null) {
                if (!AccMover.selectedCopyMove.Contains(Slot)) {
                    if (Image.color == Color.clear) return;
                    Image.color = Color.clear;
                } else if (AccMover._cvsAccessoryChange.selSrc == Slot && Image.color != defCol) {
                    Image.color = defCol;
                } else if (AccMover._cvsAccessoryChange.selSrc != Slot && Image.color != inSetCol) {
                    Image.color = inSetCol;
                } else {
                    return;
                }

                StartCoroutine(UpdateImageColor());
            }
        }

        protected override void HandleClick(bool newVal) {
            if (!newVal) {
                return;
            } else {
                StartCoroutine(UpdateSelection());
            }

            IEnumerator UpdateSelection() {
                yield return KKAPI.Utilities.CoroutineUtils.WaitForEndOfFrame;
                if (Event.current.shift) {
                    AccMover._cvsAccessoryChange.selSrc = Slot;
                    for (int i = Math.Min(Slot, prevSel); i <= Math.Max(Slot, prevSel); i++)
                        if (accMoveSelectors.TryGetValue(i, out var rangeSelector) && rangeSelector != null) {
                            if (!AccMover.selectedCopyMove.Contains(i))
                                rangeSelector.Select();
                        } else {
                            AccMover.selectedCopyMove.Remove(i);
                        }
                } else if (Event.current.control) {
                    if (AccMover.selectedCopyMove.Contains(Slot)) {
                        if (AccMover.selectedCopyMove.Count > 1) {
                            if (prevSel == Slot) {
                                // Get a "random" new primary selected element
                                var iter = AccMover.selectedCopyMove.GetEnumerator();
                                iter.MoveNext();
                                AccMover._cvsAccessoryChange.selSrc = iter.Current;
                            } else {
                                AccMover._cvsAccessoryChange.selSrc = prevSel;
                            }

                            Deselect();
                        }
                    } else {
                        AccMover._cvsAccessoryChange.selSrc = Slot;
                        if (!AccMover.selectedCopyMove.Contains(Slot))
                            Select();
                    }
                } else {
                    foreach (int i in AccMover.selectedCopyMove.ToList()) {
                        if (accMoveSelectors.TryGetValue(i, out var selector) && selector != null)
                            selector.Deselect();
                        else
                            AccMover.selectedCopyMove.Remove(i);
                    }
                    Select();
                }
                prevSel = AccMover._cvsAccessoryChange.selSrc;
            }
        }

        private void OnDestroy() {
            if (accMoveSelectors.TryGetValue(Slot, out var existing) && existing == this) {
                accMoveSelectors.Remove(Slot);
                AccMover.selectedCopyMove.Remove(Slot);
            }
        }

        protected override void Select() {
            if (AccMover.selectedCopyMove.Add(Slot)) {
                Image.color = AccMover._cvsAccessoryChange.selSrc == Slot ? defCol : inSetCol;
                StartCoroutine(UpdateImageColor());
            }
        }

        protected override void Deselect() {
            if (AccMover.selectedCopyMove.Remove(Slot)) {
                Image.color = Color.clear;
                StartCoroutine(UpdateImageColor());
            }
        }
    }

    // Selector for accessory movement in physical space
    internal class SelectorAccTransform : SelectorBase {
        internal static readonly Dictionary<int, SelectorAccTransform> accTransformSelectors = new Dictionary<int, SelectorAccTransform>();

        private static Color prevSelCol = new Color(1, 0, 0.5f);
        private static Color defCol = Color.white;
        private static Color inSetCol = new Color(0.5f, 0.5f, 0.5f);

        internal static int prevSel = 1;

        private static bool _isCopy = false;
        internal static bool IsCopy {
            get { return _isCopy; }
            set { 
                _isCopy = value;
                if (value)
                    foreach (var i in AccMover.selectedTransform.ToList()) {
                        if (accTransformSelectors.TryGetValue(i, out var selector) && selector != null)
                            selector.Deselect();
                        else
                            AccMover.selectedTransform.Remove(i);
                    }
            }
        }
        private static bool _isTransfer = false;
        internal static bool IsTransfer {
            get { return _isTransfer; }
            set {
                _isTransfer = value;
                if (value)
                    foreach (var i in AccMover.selectedTransform.ToList()) {
                        if (accTransformSelectors.TryGetValue(i, out var selector) && selector != null)
                            selector.Deselect();
                        else
                            AccMover.selectedTransform.Remove(i);
                    }
            }
        }

        private Toggle.ToggleEvent storedEvent;
        private Toggle.ToggleEvent selfEvent;
        private Toggle tgl;

        private void Start() {
            if (int.TryParse(gameObject.name.Replace("tglSlot", ""), out int parsedSlot)) {
                Slot = parsedSlot;
                accTransformSelectors[Slot] = this;
            } else {
                throw new EntryPointNotFoundException("Couldn't parse slot number for SelectorAccTransform!");
            }

            Image = gameObject.transform.GetChild(0).GetComponent<Image>();
            tgl = gameObject.GetComponent<Toggle>();

            storedEvent = tgl.onValueChanged;
            storedEvent.AddListener(newVal => {
                if (!newVal) return;
                foreach (int i in AccMover.selectedTransform.ToList()) {
                    if (accTransformSelectors.TryGetValue(i, out var selector) && selector != null)
                        selector.Deselect();
                    else
                        AccMover.selectedTransform.Remove(i);
                }
                Select();
                prevSel = Slot;
            });

            selfEvent = new Toggle.ToggleEvent();
            selfEvent.AddListener(HandleClick);
        }

        private void Update() {
            if (prevSel > AccMover._cvsAccessoryChange.cmpAcsChangeSlot.cvsAccessory.Length) {
                prevSel = 1;
            }

            if ((Event.current.shift || Event.current.control) && tgl.onValueChanged != selfEvent && !IsCopy && !IsTransfer) {
                tgl.onValueChanged = selfEvent;
            } else if ((IsCopy || IsTransfer) || (!Event.current.shift && !Event.current.control && tgl.onValueChanged != storedEvent)) {
                tgl.onValueChanged = storedEvent;
            }

            if (Image != null) {
                if (!AccMover.selectedTransform.Contains(Slot)) {
                    if (Image.color == defCol) return;
                    Image.color = defCol;
                } else if (prevSel == Slot && Image.color != prevSelCol) {
                    Image.color = prevSelCol;
                } else if (prevSel != Slot && Image.color != inSetCol) {
                    Image.color = inSetCol;
                } else {
                    return;
                }

                StartCoroutine(UpdateImageColor());
            }
        }

        protected override void HandleClick(bool newVal) {
            if (!newVal) return;
            int selectSlot = Singleton<CustomBase>.Instance.selectSlot;
            if (selectSlot == Slot - 1) return;

            transform.parent.GetChild(selectSlot).GetComponent<Toggle>().isOn = true;
            if (Event.current.control) {
                if (AccMover.selectedTransform.Contains(Slot)) {
                    if (Slot == prevSel) {
                        prevSel = selectSlot + 1;
                    }
                    Deselect();
                } else {
                    prevSel = Slot;
                    Select();
                }
            } else if (Event.current.shift) {
                int prevPrevSel = prevSel;
                prevSel = Slot;
                for (int i = Math.Min(Slot, prevPrevSel); i <= Math.Max(Slot, prevPrevSel); i++) {
                    if (accTransformSelectors.TryGetValue(i, out var rangeSelector) && rangeSelector != null)
                        rangeSelector.Select();
                }
            }
        }

        private void OnDestroy() {
            if (accTransformSelectors.TryGetValue(Slot, out var existing) && existing == this) {
                accTransformSelectors.Remove(Slot);
                AccMover.selectedTransform.Remove(Slot);
            }
        }

        protected override void Select() {
            if (AccMover.selectedTransform.Add(Slot)) {
                Image.color = prevSel == Slot ? prevSelCol : inSetCol;
                StartCoroutine(UpdateImageColor());
            }
        }

        protected override void Deselect() {
            if (AccMover.selectedTransform.Remove(Slot)) {
                Image.color = defCol;
                StartCoroutine(UpdateImageColor());
            }
        }
    }
}
