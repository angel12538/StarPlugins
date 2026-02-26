using TMPro;
using System;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;

namespace AccMover {
    class MultiSelectDropdownToggle : UIBehaviour {
        public Toggle parent;

        public override void Awake() {
            base.Awake();
            parent = GetComponent<Toggle>();
            parent.onValueChanged.AddListener(OnCheck);
        }

        void OnCheck(bool check) {
            GetComponentInParent<MultiSelectDropdown>().OnToggle(transform.parent.parent.GetSiblingIndex() - 1, check);
        }
    }

    class MultiSelectDropdown : UIBehaviour {
        public string CaptionText {
            get {
                return m_Dropdown.m_CaptionText.text;
            }
            set {
                m_Dropdown.m_CaptionText.text = value;
            }
        }

        TMP_Dropdown m_Dropdown;
        public HashSet<int> selected = new HashSet<int>();
        public Action<HashSet<int>> onSelectChanged = null;

        public override void Awake() {
            base.Awake();
            m_Dropdown = GetComponent<TMP_Dropdown>();
            selected.Add(m_Dropdown.value);
        }

        public void OnToggle(int index, bool check) {
            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();

            int allIndex = toggles.Length - 1;

            if (index == allIndex) {
                if (check) {
                    for (int i = 0; i < toggles.Length; i++)
                        selected.Add(i);
                } else {
                    selected.Clear();
                }
            } else {
                if (check) {
                    selected.Add(index);

                    if (selected.Count == toggles.Length - 1 && !selected.Contains(allIndex))
                        selected.Add(allIndex);
                } else {
                    selected.Remove(index);
                    selected.Remove(allIndex);
                }
            }

            SyncToggleState();
        }

        public void SyncToggleState() {
            onSelectChanged?.Invoke(selected);

            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();
            for (int i = 0; i < toggles.Length; i++) {
                toggles[i].parent.Set(selected.Contains(i), false);
            }

            RefreshCaption();
        }

        public void SetOne(int index) {
            selected.Clear();

            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();
            if (index == toggles.Length - 1) {
                for (int i = 0; i < toggles.Length; i++)
                    selected.Add(i);
            } else {
                selected.Add(index);
            }

            SyncToggleState();
        }

        public void SetAll() {
            var toggles = GetComponentsInChildren<MultiSelectDropdownToggle>();
            selected.Clear();
            for (int i = 0; i < toggles.Length; i++)
                selected.Add(i);

            SyncToggleState();
        }

        public void RefreshCaption() {
            if (!m_Dropdown)
                return;

            if (selected.Count == 1) {
                // CaptionText = m_Dropdown.options[selected.ToList()[0]].text;
            } else if (selected.Count < m_Dropdown.options.Count) {
                CaptionText = "Multiple";
            } else {
                CaptionText = "All";
            }
        }
    }
}
