using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.UIElements;

using Engine.Animation;
using Engine.Game.App.BaseApp;
using Engine.UI.Bitty;
using Engine.Utility;

namespace Engine.UI {

    // The UI Toolkit backend. Together with VisualElementTweenTarget, this is one of only two
    // files in the engine allowed to reference UnityEngine.UIElements. The Phase 2 gate greps
    // for leaks outside these two — if a UIElements type ever appears above the provider layer,
    // the seam has failed and the platform is no longer swappable.
    public class UIToolkitBackend : IUIBackend, IUIFloatingStickBackend,
        IUIBackendInteractable, IUIBackendElementAlpha, IUIBackendElementGeometry {

        private static UIToolkitBackend _instance = null;

        public static UIToolkitBackend Instance {
            get {

                if (_instance == null) {
                    _instance = new UIToolkitBackend();
                }

                return _instance;
            }
        }

        // Resources path prefix for LoadView. Set by the app if its UXML lives elsewhere.
        public static string viewPath = "ui/views/";

        private readonly List<VisualElement> roots = new List<VisualElement>();
        private int _currentPointerId = -1;

        public bool Handles(object native) {
            return native is VisualElement;
        }

        // UIRef.alive cannot see a torn-down toolkit view (a VisualElement is not a
        // UnityEngine.Object, so the == null trick that catches a destroyed GameObject host does
        // not transfer), which broke UIRef's documented promise that every backend op no-ops on a
        // dead ref instead of throwing. HostAlive supplies the half UIRef cannot: the liveness of
        // the GameObject that owns the view. Every op resolves through here, so the promise now
        // holds for all of them rather than for the two (Show/Hide) that had learned it the hard
        // way. An element belonging to no tracked view is left alone — see HostAlive.
        private VisualElement El(UIRef r) {

            if (r == null || !r.alive) {
                return null;
            }

            VisualElement el = r.native as VisualElement;

            if (el == null || !HostAlive(el)) {
                return null;
            }

            return el;
        }

        // ROOTS / BRIDGE
        // Minimal click + pointer wiring so the backend has a real pointer source. Chunk 2.8
        // builds the full UIToolkitClickBridge on top of this (button audio, data payloads,
        // the UICamera.Raycast coexistence guard).

        public void RegisterRoot(VisualElement root) {

            if (root == null || roots.Contains(root)) {
                return;
            }

            roots.Add(root);

            // Bubbling, not trickle-down: the click must reach the element that was actually
            // hit, so its name is what gets broadcast.
            root.RegisterCallback<ClickEvent>(OnClick);
            root.RegisterCallback<PointerDownEvent>(OnPointerDown);

            // The VALUE bridge (3A). Same idea as the click bridge one line up: one bubbling
            // callback per root, and the element's own name is the broadcast key. A migrated
            // slider/toggle/textfield reaches the existing name-keyed OnSliderChange /
            // OnCheckboxChange / OnProfileInputChanged handlers with no per-widget MonoBehaviour
            // (NGUI needed a SliderEvents/CheckboxEvents component on each; UI Toolkit does not).
            root.RegisterCallback<ChangeEvent<float>>(OnSliderChanged);
            root.RegisterCallback<ChangeEvent<bool>>(OnToggleChanged);
            root.RegisterCallback<ChangeEvent<string>>(OnInputChanged);
        }

        public void UnregisterRoot(VisualElement root) {

            if (root == null || !roots.Contains(root)) {
                return;
            }

            root.UnregisterCallback<ClickEvent>(OnClick);
            root.UnregisterCallback<PointerDownEvent>(OnPointerDown);

            root.UnregisterCallback<ChangeEvent<float>>(OnSliderChanged);
            root.UnregisterCallback<ChangeEvent<bool>>(OnToggleChanged);
            root.UnregisterCallback<ChangeEvent<string>>(OnInputChanged);

            roots.Remove(root);
        }

        private void OnClick(ClickEvent evt) {

            VisualElement el = evt.target as VisualElement;

            if (el == null || string.IsNullOrEmpty(el.name)) {
                return;
            }

            // The whole reason the pilot is cheap: the click path is already name-keyed, so
            // broadcasting the element name reaches every existing OnButtonClickEventHandler
            // (string) unmodified. No new event model, no per-panel rewiring.
            UIEvents.BroadcastClick(el.name);
        }

        private void OnPointerDown(PointerDownEvent evt) {
            _currentPointerId = evt.pointerId;
        }

        // VALUE bridge handlers. Guard on the element name: a ScrollView's internal scroller is a
        // Slider too and fires ChangeEvent<float>, but its name is "unity-..."; real widgets carry
        // the prefab GameObject name (e.g. "SliderAudioMusicVolume"). Skipping the "unity-" prefix
        // keeps scroll gestures off the value bus.

        private static bool IsBridgedControl(VisualElement el) {

            return el != null
                && !string.IsNullOrEmpty(el.name)
                && !el.name.StartsWith("unity-");
        }

        private void OnSliderChanged(ChangeEvent<float> evt) {

            VisualElement el = evt.target as VisualElement;

            if (!IsBridgedControl(el)) {
                return;
            }

            UIEvents.BroadcastSliderChange(el.name, evt.newValue);
        }

        private void OnToggleChanged(ChangeEvent<bool> evt) {

            VisualElement el = evt.target as VisualElement;

            if (!IsBridgedControl(el)) {
                return;
            }

            UIEvents.BroadcastCheckboxChange(el.name, evt.newValue);
        }

        private void OnInputChanged(ChangeEvent<string> evt) {

            VisualElement el = evt.target as VisualElement;

            if (!IsBridgedControl(el)) {
                return;
            }

            UIEvents.BroadcastInputChange(el.name, evt.newValue);
        }

        // RESOLUTION

        // Q() is already a descendant query, which is the UI Toolkit idiom — there is no
        // meaningful direct-child-only lookup the way Transform.Find is. Resolve and
        // ResolveDeep therefore coincide here; they differ only on the GameObject backend.
        public UIRef Resolve(UIRef root, string name) {

            VisualElement el = El(root);

            if (el == null || string.IsNullOrEmpty(name)) {
                return UIRef.none;
            }

            VisualElement found = el.Q(name);

            if (found == null) {
                return UIRef.none;
            }

            return UIRef.Of(found, found.name);
        }

        public UIRef ResolveDeep(UIRef root, string name) {
            return Resolve(root, name);
        }

        public List<UIRef> ResolveLike(UIRef root, string code) {

            List<UIRef> results = new List<UIRef>();

            VisualElement el = El(root);

            if (el == null || string.IsNullOrEmpty(code)) {
                return results;
            }

            el.Query<VisualElement>().ForEach(child => {

                if (!string.IsNullOrEmpty(child.name) && child.name.Contains(code)) {
                    results.Add(UIRef.Of(child, child.name));
                }
            });

            return results;
        }

        // LABELS

        public void SetLabelValue(UIRef r, string val) {

            TextElement text = El(r) as TextElement;

            if (text == null) {
                return;
            }

            // A game write OWNS the label from here on: drop any "@loc:" binding it was authored
            // with, or the next language change re-applies the authored PLACEHOLDER key over the
            // runtime value (Results showed "LEVEL 10-10" / "PLANET 426" after a switch). Before
            // the equality early-out on purpose -- writing the text it already shows is still a
            // write. SetLabelLocalized re-registers right after calling this, so it keeps its own
            // binding.
            UIToolkitLocalization.Release(text);

            if (text.text == val) {
                return;
            }

            text.text = val;
        }

        public string GetLabelValue(UIRef r) {

            TextElement text = El(r) as TextElement;

            if (text == null) {
                // null, not "" — matches the GameObject backend, whose callers distinguish them.
                return null;
            }

            return text.text;
        }

        public void SetLabelColor(UIRef r, Color c) {
            ColorTween(El(r), c);
        }

        // INPUTS

        public void SetInputValue(UIRef r, string val) {

            TextField field = El(r) as TextField;

            if (field == null) {
                return;
            }

            field.value = val;
        }

        public string GetInputValue(UIRef r) {

            TextField field = El(r) as TextField;

            if (field == null) {
                return null;
            }

            return field.value;
        }

        // SLIDERS

        public void SetSliderValue(UIRef r, float val) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            Slider slider = el as Slider;

            if (slider != null) {
                slider.value = val;
                return;
            }

            Scroller scroller = el as Scroller;

            if (scroller != null) {
                scroller.value = val;
                return;
            }

            // Mirrors the GameObject backend's Slider → Scrollbar → Image-as-fill fallback.
            SetImageFillValue(r, val);
        }

        public void SetSliderHandlerChange(UIRef r, Action<float> onChange) {

            VisualElement el = El(r);

            if (el == null || onChange == null) {
                return;
            }

            Slider slider = el as Slider;

            if (slider != null) {
                slider.RegisterValueChangedCallback(evt => onChange(evt.newValue));
                return;
            }

            Scroller scroller = el as Scroller;

            if (scroller != null) {
                scroller.valueChanged += onChange;
            }
        }

        public float GetSliderValue(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return 0f;
            }

            Slider slider = el as Slider;

            if (slider != null) {
                return slider.value;
            }

            Scroller scroller = el as Scroller;

            if (scroller != null) {
                return scroller.value;
            }

            return GetImageFillValue(r);
        }

        // TOGGLES

        public void SetToggleValue(UIRef r, bool val) {

            Toggle toggle = El(r) as Toggle;

            if (toggle == null) {
                return;
            }

            toggle.value = val;
        }

        public bool GetToggleValue(UIRef r) {

            Toggle toggle = El(r) as Toggle;

            if (toggle == null) {
                return false;
            }

            return toggle.value;
        }

        // RegisterValueChangedCallback, not the `this.value = x` setter path: the callback only
        // fires when the value actually changes, and SetToggleValue goes through `toggle.value`
        // too. A panel that answers a change by re-syncing every toggle (which is exactly what
        // BaseGameUIPanelSettingsControls.SyncCheckedState does) would otherwise re-enter here
        // for each one. Toolkit suppresses the callback when the new value equals the old, so
        // the re-sync settles instead of looping -- but a handler that flips the value it was
        // told about will still recurse, and that is on the caller.
        public void SetToggleHandlerChange(UIRef r, Action<bool> onChange) {

            Toggle toggle = El(r) as Toggle;

            if (toggle == null || onChange == null) {
                return;
            }

            toggle.RegisterValueChangedCallback(evt => onChange(evt.newValue));
        }

        // DROPDOWNS

        public void SetDropdownChoices(UIRef r, List<string> choices) {

            DropdownField dropdown = El(r) as DropdownField;

            // dropdown.panel == null: the documented UIRef.alive gap (uiref-alive-lies-about-
            // destroyed-view-host) -- a torn-down view's VisualElement is not a UnityEngine.Object,
            // so `r.alive` still reports true even after its PanelRenderer GameObject (and thus
            // this element's spot in a live panel) is gone. Writing choices/value into that
            // orphaned element NREs deep inside UI Toolkit's own TextElement.SetValueWithoutNotify
            // -- observed in-Editor from a panel re-shown before its previous instance's toolkit
            // view finished tearing down.
            if (dropdown == null || dropdown.panel == null) {
                return;
            }

            dropdown.choices = choices ?? new List<string>();
        }

        public void SetDropdownIndex(UIRef r, int index, bool notify = false) {

            DropdownField dropdown = El(r) as DropdownField;

            if (dropdown == null || dropdown.panel == null || dropdown.choices == null
                    || index < 0 || index >= dropdown.choices.Count) {
                return;
            }

            string val = dropdown.choices[index];

            if (notify) {
                dropdown.value = val;
            }
            else {
                dropdown.SetValueWithoutNotify(val);
            }
        }

        public int GetDropdownIndex(UIRef r) {

            DropdownField dropdown = El(r) as DropdownField;

            if (dropdown == null || dropdown.choices == null) {
                return -1;
            }

            return dropdown.choices.IndexOf(dropdown.value);
        }

        public void SetDropdownHandlerChange(UIRef r, Action<int> onChange) {

            DropdownField dropdown = El(r) as DropdownField;

            if (dropdown == null || onChange == null) {
                return;
            }

            dropdown.RegisterValueChangedCallback(evt => {
                onChange(dropdown.choices != null ? dropdown.choices.IndexOf(evt.newValue) : -1);
            });
        }

        // IMAGES

        // UI Toolkit has no fillAmount. Horizontal width-percent is the fill model for v1 —
        // it covers progress bars and meters, which is every current consumer (SetImageFillValue
        // has zero call sites today; fills arrive through SetSliderValue's fallback).
        // Radial/vertical gauges land with the HUD in 3H, as a dedicated fill element.
        public void SetImageFillValue(UIRef r, float val) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.width = Length.Percent(Mathf.Clamp01(val) * 100f);
        }

        public float GetImageFillValue(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return 0f;
            }

            if (el.style.width.keyword != StyleKeyword.Undefined) {
                return 0f;
            }

            Length w = el.style.width.value;

            if (w.unit != LengthUnit.Percent) {
                return 0f;
            }

            return w.value / 100f;
        }

        public void SetSpriteColor(UIRef r, Color c) {
            ColorTween(El(r), c);
        }

        public void SetImageTexture(UIRef r, Texture texture) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            if (texture is RenderTexture rt) {
                el.style.backgroundImage = Background.FromRenderTexture(rt);
            }
            else if (texture is Texture2D t2) {
                el.style.backgroundImage = Background.FromTexture2D(t2);
            }
            else {
                return;
            }

            // "Display exactly this texture": clear any styled tint (a themed gold tint would
            // recolor an RT's live pixels) and stretch it over the whole element — overriding any
            // placeholder background-size the class carried (e.g. the coin's shrunken gold circle).
            el.style.unityBackgroundImageTintColor = Color.white;
            el.style.backgroundSize =
                new BackgroundSize(Length.Percent(100), Length.Percent(100));
        }

        // Colors animate over .5s to match the GameObject backend, whose SetSpriteColor /
        // SetLabelColor go through TweenUtil.ColorToObject(go, c, .5f, 0f). Reuses the Phase 1
        // VisualElementTweenTarget, which already picks style.color for TextElements and
        // unityBackgroundImageTintColor for everything else — so this does not duplicate that
        // decision. Exact easing parity is confirmed at the pilot (2.10).
        // COLOR SPACE. In a LINEAR project NGUI puts a widget Color through a gamma-space vertex
        // colour, so the float the caller passes lands on screen gamma-encoded. UI Toolkit takes a
        // style colour as sRGB and applies it RAW. Measured on the achievement card icons
        // (2026-09-08): Color(1, .9751, .6392) renders (255,252,209) under NGUI and the baseline,
        // and (255,249,163) here — exactly the raw value, where .gamma gives (255,252,209).
        //
        // So every legacy colour DRIVER paints different pixels through the two backends. Convert
        // here, on the shared path both SetSpriteColor and SetLabelColor take, so a driver written
        // against NGUI needs no per-call correction. NOT applied to SetElementColor: its only
        // caller is the toolkit-native colour picker, which has no NGUI counterpart to match and
        // whose chip must agree with its own sRGB hue/saturation textures.
        private static Color ToScreenSpace(Color c) {

            if (QualitySettings.activeColorSpace != ColorSpace.Linear) {
                return c;
            }

            Color g = c.gamma;
            g.a = c.a;

            return g;
        }

        private static void ColorTween(VisualElement el, Color c) {

            if (el == null) {
                return;
            }

            c = ToScreenSpace(c);

            ITweenTarget target = TweenUtil.ResolveTarget(el);

            if (target == null) {
                return;
            }

            TweenMeta meta = new TweenMeta();
            meta.time = .5f;
            meta.delay = 0f;
            meta.stopCurrent = true;

            TweenUtil.backend.ColorTo(target, c, meta);
        }

        public void SetElementColor(UIRef r, Color c) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.backgroundColor = c;
        }

        // DRAG SURFACES

        // One pointer, captured for the duration of the press. Capture is what makes a drag that
        // leaves the element keep reporting — without it the picker stops updating the moment the
        // thumb crosses the rect edge, which is exactly where a user drags to reach 0 or 1.
        //
        // localPosition has y DOWN from the element's top-left; the reported point has y UP from
        // its bottom-left, so a caller reasons in the same orientation as the USS `bottom`/thumb
        // percentages it is about to set.
        public void SetElementDragHandler(UIRef r, Action<Vector2> onDrag) {

            VisualElement el = El(r);

            if (el == null || onDrag == null) {
                return;
            }

            Action<Vector2> report = (Vector2 local) => {

                Rect rect = el.contentRect;

                if (rect.width <= 0f || rect.height <= 0f) {
                    return;
                }

                float x = Mathf.Clamp01(local.x / rect.width);
                float y = Mathf.Clamp01(1f - (local.y / rect.height));

                onDrag(new Vector2(x, y));
            };

            el.RegisterCallback<PointerDownEvent>(evt => {
                el.CapturePointer(evt.pointerId);
                report(evt.localPosition);
                evt.StopPropagation();
            });

            el.RegisterCallback<PointerMoveEvent>(evt => {

                if (!el.HasPointerCapture(evt.pointerId)) {
                    return;
                }

                report(evt.localPosition);
                evt.StopPropagation();
            });

            el.RegisterCallback<PointerUpEvent>(evt => {

                if (el.HasPointerCapture(evt.pointerId)) {
                    el.ReleasePointer(evt.pointerId);
                }
            });
        }

        public void SetElementOffsetPercent(UIRef r, float xPercent, float yPercent) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.left = Length.Percent(Mathf.Clamp01(xPercent) * 100f);
            el.style.top = Length.Percent((1f - Mathf.Clamp01(yPercent)) * 100f);
        }

        public void SetElementStickHandler(UIRef r, Action<Vector2, bool> onStick) {

            VisualElement el = El(r);

            if (el == null || onStick == null) {
                return;
            }

            // One pointer per stick. A second finger landing on the same stick is ignored, and a
            // finger on ANOTHER stick has its own id and its own capture.
            int held = PointerId.invalidPointerId;

            // From the PANEL position, not evt.localPosition: that is local to whichever child was
            // picked (the knob art), and a stick's children are expected to sit inside it.
            // The zero is the content rect's CENTRE in the element's local space (the border box's origin): taking half
            // the content width from the local x put the zero off by the left border + padding, so a stick with an inset
            // read a few units off centre and its two sides differed.
            Action<Vector3> report = (Vector3 panelPosition) => {
                Vector2 local = el.WorldToLocal(panelPosition);
                Vector2 centre = el.contentRect.center;
                onStick(new Vector2(local.x - centre.x, centre.y - local.y), false);
            };

            Action release = () => {
                if (held == PointerId.invalidPointerId) {
                    return;
                }
                int id = held;
                held = PointerId.invalidPointerId;
                UIPlatform.SetInputHeld(ToInputId(id), false);
                if (el.HasPointerCapture(id)) {
                    el.ReleasePointer(id);
                }
                onStick(Vector2.zero, true);
            };

            el.RegisterCallback<PointerDownEvent>(evt => {
                if (held != PointerId.invalidPointerId) {
                    return;
                }
                held = evt.pointerId;
                UIPlatform.SetInputHeld(ToInputId(held), true);
                el.CapturePointer(evt.pointerId);
                report(evt.position);
                evt.StopPropagation();
            });

            el.RegisterCallback<PointerMoveEvent>(evt => {
                if (evt.pointerId != held) {
                    return;
                }
                report(evt.position);
                evt.StopPropagation();
            });

            el.RegisterCallback<PointerUpEvent>(evt => {
                if (evt.pointerId == held) {
                    release();
                    evt.StopPropagation();
                }
            });

            el.RegisterCallback<PointerCancelEvent>(evt => {
                if (evt.pointerId == held) {
                    release();
                }
            });

            el.RegisterCallback<PointerCaptureOutEvent>(evt => {
                if (evt.pointerId == held) {
                    release();
                }
            });

            // Hidden or torn down mid-drag (round ends, pause): no up event will ever come.
            el.RegisterCallback<DetachFromPanelEvent>(evt => release());
        }

        // FLOATING STICK. The legacy pads did this (GameTouchInputAxis + AxisInputPlacement-*): a
        // press in the placement zone moved the whole stick under the thumb, which is what made
        // the controls work for every thumb size and grip. The stick is moved with a style
        // translate in its parent's space, so its layout -- and the zero it returns to -- is never
        // touched.
        public void SetElementFloatingStickHandler(UIRef zoneRef, UIRef stickRef, Action<Vector2, bool> onStick) {

            VisualElement zone = El(zoneRef);
            VisualElement stick = El(stickRef);

            if (stick == null || onStick == null) {
                return;
            }

            if (zone == null) {
                SetElementStickHandler(stickRef, onStick);
                return;
            }

            int held = PointerId.invalidPointerId;
            VisualElement capturer = null;

            // Where the thumb went down, in the stick's PARENT space -- the stick's centre for the
            // rest of this press. Parent space, not panel space, so any scale above the HUD
            // cancels out and offsets stay in the layout units the anchored stick reports.
            Vector2 centre = Vector2.zero;

            Func<Vector3, Vector2> toParent = (Vector3 panelPosition) => {
                VisualElement parent = stick.parent;
                return parent != null
                    ? (Vector2)parent.WorldToLocal(panelPosition)
                    : (Vector2)panelPosition;
            };

            Action<Vector3> report = (Vector3 panelPosition) => {
                Vector2 p = toParent(panelPosition);
                onStick(new Vector2(p.x - centre.x, centre.y - p.y), false);
            };

            Action release = () => {
                if (held == PointerId.invalidPointerId) {
                    return;
                }
                int id = held;
                held = PointerId.invalidPointerId;
                UIPlatform.SetInputHeld(ToInputId(id), false);
                if (capturer != null && capturer.HasPointerCapture(id)) {
                    capturer.ReleasePointer(id);
                }
                capturer = null;
                stick.style.translate = StyleKeyword.Null;
                onStick(Vector2.zero, true);
            };

            // `floating`: a press on the zone brings the stick to the thumb; a press on the stick
            // itself leaves it where it is and measures from its own centre.
            Action<VisualElement, PointerDownEvent, bool> press = (VisualElement target, PointerDownEvent evt, bool floating) => {
                if (held != PointerId.invalidPointerId) {
                    return;
                }

                held = evt.pointerId;
                capturer = target;
                UIPlatform.SetInputHeld(ToInputId(held), true);
                target.CapturePointer(evt.pointerId);

                // The stick's home centre in parent space, from its layout (translate excluded).
                Rect home = stick.layout;
                Vector2 homeCentre = home.center;

                if (floating) {
                    centre = toParent(evt.position);
                    Vector2 shift = centre - homeCentre;
                    stick.style.translate = new Translate(shift.x, shift.y);
                }
                else {
                    centre = homeCentre;
                }

                report(evt.position);
                evt.StopPropagation();
            };

            foreach (VisualElement surface in new VisualElement[] { stick, zone }) {

                VisualElement s = surface;
                bool floating = s == zone;

                s.RegisterCallback<PointerDownEvent>(evt => press(s, evt, floating));

                s.RegisterCallback<PointerMoveEvent>(evt => {
                    if (evt.pointerId != held) {
                        return;
                    }
                    report(evt.position);
                    evt.StopPropagation();
                });

                s.RegisterCallback<PointerUpEvent>(evt => {
                    if (evt.pointerId == held) {
                        release();
                        evt.StopPropagation();
                    }
                });

                s.RegisterCallback<PointerCancelEvent>(evt => {
                    if (evt.pointerId == held) {
                        release();
                    }
                });

                s.RegisterCallback<PointerCaptureOutEvent>(evt => {
                    if (evt.pointerId == held && s == capturer) {
                        release();
                    }
                });

                // Hidden or torn down mid-drag (round ends, pause): no up event will ever come.
                s.RegisterCallback<DetachFromPanelEvent>(evt => release());
            }
        }

        // UI Toolkit pointer id -> the legacy Input id UIPlatform keys on: touches are
        // touchPointerIdBase + fingerId, the mouse is mousePointerId.
        private static int ToInputId(int pointerId) {

            if (pointerId >= PointerId.touchPointerIdBase
                && pointerId < PointerId.touchPointerIdBase + PointerId.touchPointerCount) {
                return pointerId - PointerId.touchPointerIdBase;
            }

            return UIPlatform.mouseInputId;
        }

        public void SetElementTranslate(UIRef r, Vector2 offset) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.translate = new Translate(offset.x, -offset.y);
        }

        // BUTTONS

        public bool IsButton(UIRef r) {
            return El(r) is Button;
        }

        public void SetButtonColor(UIRef r, Color c) {
            ColorTween(El(r), c);
        }

        public void SetButtonHandlerClick(UIRef r, Action onClick) {

            Button button = El(r) as Button;

            if (button == null || onClick == null) {
                return;
            }

            button.clicked += onClick;
        }

        // ENABLED / ALPHA (B1 optional capabilities)

        // SetEnabled, not pickingMode: a disabled element stops taking pointer events AND gets the
        // :disabled pseudo-state, so USS can grey it — the toolkit twin of UIButton's disabled
        // colour. It also disables the subtree, which is what disabling a button group means.
        public void SetElementEnabled(UIRef r, bool enabled) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.SetEnabled(enabled);
        }

        // enabledSelf, not enabledInHierarchy: it round-trips with SetElementEnabled, the same
        // reason IsVisible on the GameObject side reads activeSelf.
        public bool IsElementEnabled(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return true;
            }

            return el.enabledSelf;
        }

        public void SetElementAlpha(UIRef r, float alpha) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.opacity = Mathf.Clamp01(alpha);
        }

        // Inline value first, then the resolved one once attached — VisualElementTweenTarget's
        // GetAlpha rule (style.opacity.value reads 0 when nothing is set inline).
        public float GetElementAlpha(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return 1f;
            }

            if (el.style.opacity.keyword == StyleKeyword.Undefined) {
                return el.style.opacity.value;
            }

            if (el.panel != null) {
                return el.resolvedStyle.opacity;
            }

            return 1f;
        }

        // GEOMETRY (IUIBackendElementGeometry)

        // worldBound, not resolvedStyle width/height: worldBound already carries every ancestor's
        // scale (a view scaled into design space, a scale-in preset), which is the size the
        // element really occupies; resolvedStyle is the unscaled layout box. Both are in panel
        // POINTS, so scaledPixelsPerPoint turns them into the screen pixels an RT must match.
        // Before the first layout worldBound is NaN — the resolved box is tried, then zero.
        // Reads cached layout only: no allocation, safe to call every frame.
        public bool TryGetElementPixelSize(UIRef r, out Vector2 pixelSize) {

            pixelSize = Vector2.zero;

            VisualElement el = El(r);

            // panel == null: recycled or never attached (see HostAlive) — not alive.
            if (el == null || el.panel == null) {
                return false;
            }

            Rect wb = el.worldBound;
            float w = wb.width;
            float h = wb.height;

            if (float.IsNaN(w) || float.IsNaN(h)) {
                w = el.resolvedStyle.width;
                h = el.resolvedStyle.height;
            }

            if (float.IsNaN(w) || float.IsNaN(h)) {
                return true;
            }

            float ppp = el.scaledPixelsPerPoint;

            if (float.IsNaN(ppp) || ppp <= 0f) {
                ppp = 1f;
            }

            pixelSize = new Vector2(Mathf.Max(0f, w) * ppp, Mathf.Max(0f, h) * ppp);

            return true;
        }

        // VISIBILITY

        // A VisualElement is NOT a UnityEngine.Object, so UIRef.alive cannot see that the
        // PanelRenderer GameObject which owned it has been destroyed — it reports a torn-down
        // view as perfectly alive. Unity destroys scene objects in arbitrary order on play-mode
        // exit and scene unload, so a panel's OnDisable routinely reaches a view whose host is
        // already gone, and writing an inline style on one of those throws a NullReferenceException
        // from inside UIElements itself (InlineStyleAccess.ApplyStyleValue). Observed on the
        // header: OnDisable -> FreeToolkitView -> FreeCharacterLargeView -> UnstageCharacterLarge
        // -> HideObject(characterLargeView).
        //
        // viewHosts is the authority: it maps a view's subtree root to the GameObject that owns
        // it, and Unity's == null on that GameObject is exactly the "already destroyed" signal
        // UIRef cannot provide. Walk up to the nearest tracked root; an element that belongs to no
        // tracked view is left alone (permissive — nothing to say about it).
        // DestroyView drops the viewHosts entry as it frees, so a lookup alone goes PERMISSIVE
        // exactly when it matters most: after the free, the walk finds nothing tracked, answers
        // "alive", and the next style write throws. The freed root carries this marker class to
        // cover that gap — but ONLY for the frame of the free: Unity recycles the view's elements
        // a frame later and the class list goes with them (measured). The panel fallback at the
        // end of HostAlive is what covers every frame after that; this marker is what covers the
        // frame where the elements still look intact.
        private const string freedViewClass = "engine-ui-view-freed";

        private bool HostAlive(VisualElement el) {

            VisualElement node = el;

            while (node != null) {

                // Cheapest test first: this one is a list scan on the element itself, while the
                // lookup below hashes. SetElementTranslate runs per frame while a stick is held.
                if (node.ClassListContains(freedViewClass)) {
                    return false;
                }

                GameObject go = null;

                if (viewHosts.TryGetValue(node, out go)) {
                    return go != null;
                }

                node = node.parent;
            }

            // Nothing tracked above this element. Two very different worlds end up here, and the
            // panel tells them apart.
            //
            // The marker above only survives the frame of the free: ONE FRAME after the host
            // PanelRenderer is destroyed, Unity RECYCLES the elements of that view — measured, a
            // freed root comes back with an empty class list, childCount 0 and parent null, and
            // its children are orphaned the same way. So from the next frame the marker is gone,
            // the walk cannot reach a tracked root from a stale CHILD ref (it has no parent any
            // more), and a lookup-only test goes permissive exactly when the ref is most dangerous
            // — which is how the sticks kept throwing. A recycled element reports panel == null;
            // every element of a live view reports a panel. That is the signal that outlives the
            // teardown, so it is the one this falls back to.
            //
            // The cost of it: an element BUILT BUT NEVER ATTACHED also has no panel, so ops on one
            // no-op rather than apply. That is the contract this class exists to keep ("nothing
            // happens", never an exception) and nothing in this repo writes through the backend
            // before attach — LoadView adds the built tree to the panel root before it ever hands
            // out a UIRef. If a caller ever needs pre-attach writes, give the element a tracked
            // ancestor rather than weakening this.
            return el.panel != null;
        }

        // display, not visibility: display removes the element from layout, which is what
        // SetActive does on the GameObject side. Tweens must never call these (gate learning #1).
        public void Show(UIRef r) {

            VisualElement el = El(r);

            if (el == null || !HostAlive(el)) {
                return;
            }

            el.style.display = DisplayStyle.Flex;
        }

        public void Hide(UIRef r) {

            VisualElement el = El(r);

            if (el == null || !HostAlive(el)) {
                return;
            }

            el.style.display = DisplayStyle.None;
        }

        public bool IsVisible(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return false;
            }

            if (el.style.display.keyword == StyleKeyword.Undefined) {
                return el.style.display.value != DisplayStyle.None;
            }

            if (el.panel != null) {
                return el.resolvedStyle.display != DisplayStyle.None;
            }

            return true;
        }

        // LAYOUT

        // UIGrid.Reposition() exists because NGUI had no layout engine. UI Toolkit does — a
        // grid is flex-wrap in USS and reflows itself. This is intentionally a no-op, not a
        // gap: the 2 GridReposition call sites become free once their panels are UXML.
        public void GridReposition(UIRef r) {
        }

        // VIEW LIFECYCLE
        //
        // Each migrated panel gets its OWN PanelRenderer (Unity 6.5's replacement for the
        // deprecated UIDocument). A view is a GameObject carrying a PanelRenderer with the view's
        // VisualTreeAsset assigned. This is what makes load/unload real: destroying that
        // GameObject drops the UXML — the persistent one-UIDocument-holds-everything model never
        // unloaded anything.
        //
        // PanelSettings is supplied by the scene host (UIToolkitHost) at startup; all views share
        // it (one runtime panel, many renderer subtrees) so we don't pay a render target per view.
        //
        // Loading is DEFERRED: PanelRenderer builds its tree on a later panel update and hands the
        // root to its reload callback. So LoadView takes a continuation and fires it from there.

        public static PanelSettings panelSettings;

        // view-subtree root -> the PanelRenderer GameObject that owns it (for DestroyView).
        private readonly Dictionary<VisualElement, GameObject> viewHosts
            = new Dictionary<VisualElement, GameObject>();

        private int _nextSortingOrder = 100;

        public void LoadView(string viewKey, Action<UIRef> onReady) {
            LoadView(viewKey, UILayers.auto, onReady);
        }

        public void LoadView(string viewKey, int sortingOrder, Action<UIRef> onReady) {

            if (onReady == null) {
                return;
            }

            if (string.IsNullOrEmpty(viewKey)) {
                onReady(UIRef.none);
                return;
            }

            // A view resolves one of two ways under the same key:
            //   * a UXML VisualTreeAsset  -> app-IP screens authored native (credits, menus)
            //   * a bitty JSON TextAsset  -> data-driven screens built at runtime (settings rows)
            // UXML wins if both exist. Resources.Load is type-disambiguated, so a .uxml and a .json
            // at the same path never collide. This is the D6 template/bitty split at the load seam.
            VisualTreeAsset asset = Resources.Load<VisualTreeAsset>(viewPath + viewKey);
            BittyNode bitty = null;

            if (asset == null) {

                TextAsset json = Resources.Load<TextAsset>(viewPath + viewKey);

                if (json != null) {

                    bitty = BittyParser.Parse(json.text);

                    if (bitty != null) {
                        // Bitty builds its own VisualElements; PanelRenderer still needs SOME
                        // VisualTreeAsset to spin up a panel and fire the reload callback, so a
                        // shared empty host stub stands in and we graft the built tree under it.
                        asset = BittyHostAsset();

                        // Retain the parsed tree: AddListItem rebuilds dynamic list rows from the
                        // declared "<X>Template" node (VisualElements can't deep-clone). Freed
                        // with the view in DestroyView.
                        _bittyTrees[viewKey] = bitty;
                    }
                }
            }

            if (asset == null) {
                LogUtil.LogWarning("UIToolkitBackend.LoadView: no UXML or bitty view at "
                    + viewPath + viewKey);
                onReady(UIRef.none);
                return;
            }

            if (panelSettings == null) {
                LogUtil.LogWarning("UIToolkitBackend.LoadView: no PanelSettings registered "
                    + "(is UIToolkitHost in the scene?); cannot host '" + viewKey + "'");
                onReady(UIRef.none);
                return;
            }

            GameObject go = new GameObject("uitk-" + viewKey);
            PanelRenderer renderer = go.AddComponent<PanelRenderer>();
            renderer.panelSettings = panelSettings;
            // Explicit band (UILayers.chrome/overlay) when the panel declares one; otherwise the
            // original auto-assign, which is load order within the panel band.
            renderer.sortingOrder =
                sortingOrder == UILayers.auto ? _nextSortingOrder++ : sortingOrder;

            bool[] delivered = { false };
            BittyNode bittyToBuild = bitty;

            PanelRenderer.UIReloadCallback cb = null;
            cb = (r, root) => {

                if (delivered[0] || root == null) {
                    return;
                }

                delivered[0] = true;

                VisualElement viewRoot;

                if (bittyToBuild != null) {

                    // Build the data-driven tree and attach it straight to `root`. Its root node is
                    // named viewKey (unique), so this stays isolated even when several bitty views
                    // share one PanelSettings and `root` is the shared panel root — a generic
                    // host-element lookup would ambiguously match another open view's stub. The
                    // stub asset exists only to spin the PanelRenderer up; nothing is read from it.
                    VisualElement built = BittyToolkitBuilder.Build(bittyToBuild);

                    if (built != null) {
                        root.Add(built);
                    }

                    viewRoot = built ?? root;
                }
                else {
                    // The callback's `root` may be the shared panel root when views share a
                    // PanelSettings. Bind and show/hide against THIS view's own subtree, found by
                    // the UXML root's name, so one panel's ops never touch another's. Fall back to
                    // root only if the named element isn't found (shouldn't happen).
                    viewRoot = root.Q(viewKey) ?? root;
                }

                RegisterRoot(viewRoot);

                // Clear any freed mark. Measured today, LoadView always builds a NEW host and a
                // fresh root, so this never fires on the current path — it is insurance for the
                // shared-PanelSettings case, where viewRoot is found by name inside a panel root
                // that OUTLIVES the view and a reload could hand back an element a previous
                // DestroyView marked. Registration is the authoritative "this subtree is live
                // again"; keep it even though it is currently a no-op.
                viewRoot.RemoveFromClassList(freedViewClass);

                viewHosts[viewRoot] = go;

                // A bitty-built tree already resolved its "@loc:" text at Build() time (see
                // BittyToolkitBuilder.Loc), so this is a no-op there -- nothing left starting
                // with the marker to find. A UXML tree's Labels/Buttons still carry the literal
                // "@loc:key" text an author typed into the asset, so this is where THAT resolves.
                UIToolkitLocalization.ScanAndLocalize(viewRoot);

                ConfigureScrollViews(viewRoot);
                ConfigurePicking(viewRoot);

                onReady(UIRef.Of(viewRoot, viewKey));
            };

            renderer.RegisterUIReloadCallback(cb);

            // Assign last: this is what marks the renderer dirty and schedules the deferred load.
            renderer.visualTreeAsset = asset;
        }

        // The shared empty stub every bitty view is hosted in (see LoadView). One asset, loaded
        // once: it produces a single #bitty-host element the built tree is grafted under. Missing
        // stub is a content bug — bitty views cannot render without it — so it warns loudly.
        private static VisualTreeAsset _bittyHost;

        private static VisualTreeAsset BittyHostAsset() {

            if (_bittyHost == null) {
                _bittyHost = Resources.Load<VisualTreeAsset>("ui/bitty-host");

                if (_bittyHost == null) {
                    LogUtil.LogWarning("UIToolkitBackend: no Resources/ui/bitty-host.uxml — "
                        + "bitty views cannot be hosted");
                }
            }

            return _bittyHost;
        }

        // Frees the UXML: destroying the PanelRenderer GameObject is the whole point of the
        // per-panel model. Unregisters the click bridge for that view's root first.
        public void DestroyView(UIRef view) {

            VisualElement el = El(view);

            if (el == null) {
                return;
            }

            if (view != null && !string.IsNullOrEmpty(view.name)) {
                _bittyTrees.Remove(view.name);
            }

            UnregisterRoot(el);

            // Mark BEFORE destroying the host: from here on every op on this subtree must no-op,
            // including the ones a panel's own OnDisable/OnDestroy fires after the free (the HUD
            // sticks were writing a knob style straight into a destroyed view). The mark is what
            // HostAlive reads once the map entry below is gone.
            el.AddToClassList(freedViewClass);

            GameObject go = null;

            if (viewHosts.TryGetValue(el, out go)) {
                viewHosts.Remove(el);

                if (go != null) {
                    UnityEngine.Object.Destroy(go);
                }
            }
        }

        // LISTS (wave 3D — bitty list pattern)
        //
        // Parsed bitty trees, retained per viewKey so dynamic rows can be REBUILT from the
        // declared template node (VisualElements have no deep-clone).
        private readonly Dictionary<string, BittyNode> _bittyTrees =
            new Dictionary<string, BittyNode>();

        public UIRef AddListItem(UIRef view, string listName, string templateName, string itemName) {

            VisualElement content = ListContent(view, listName);

            if (content == null) {
                return UIRef.none;
            }

            BittyNode tree = null;

            if (view == null || string.IsNullOrEmpty(view.name)
                    || !_bittyTrees.TryGetValue(view.name, out tree)) {
                return UIRef.none;
            }

            BittyNode template = FindBittyNode(tree, templateName);

            if (template == null) {
                LogUtil.LogWarning("UIToolkitBackend.AddListItem: no template node '"
                    + templateName + "' in view '" + view.name + "'");
                return UIRef.none;
            }

            VisualElement row = BittyToolkitBuilder.Build(template);

            if (row == null) {
                return UIRef.none;
            }

            row.name = itemName;
            row.RemoveFromClassList("list-item-template");

            content.Add(row);

            return UIRef.Of(row, itemName);
        }

        public void SetElementName(UIRef r, string name) {

            VisualElement el = El(r);

            if (el == null || string.IsNullOrEmpty(name)) {
                return;
            }

            el.name = name;
        }

        public void ClearListItems(UIRef view, string listName) {

            VisualElement content = ListContent(view, listName);

            if (content == null) {
                return;
            }

            List<VisualElement> doomed = null;

            foreach (VisualElement child in content.Children()) {

                if (child.ClassListContains("list-item-template")) {
                    continue;
                }

                if (doomed == null) {
                    doomed = new List<VisualElement>();
                }

                doomed.Add(child);
            }

            if (doomed == null) {
                return;
            }

            for (int i = 0; i < doomed.Count; i++) {
                doomed[i].RemoveFromHierarchy();
            }
        }

        // The single content container an expanded list keeps its rows in (.list-content under
        // the named scrollview; ExpandList guarantees it). Falls back to the list element itself
        // so a hand-authored ScrollView without the wrapper still works.
        private VisualElement ListContent(UIRef view, string listName) {

            VisualElement root = El(view);

            if (root == null) {
                return null;
            }

            VisualElement listEl = root.name == listName ? root : root.Q(listName);

            if (listEl == null) {
                return null;
            }

            return listEl.Q(null, "list-content") ?? listEl;
        }

        private static BittyNode FindBittyNode(BittyNode node, string name) {

            if (node == null) {
                return null;
            }

            if (node.name == name) {
                return node;
            }

            for (int i = 0; i < node.children.Count; i++) {

                BittyNode found = FindBittyNode(node.children[i], name);

                if (found != null) {
                    return found;
                }
            }

            return null;
        }

        // SCROLLERS
        //
        // The reusable scroll pattern (credits, worlds, levels, statistics, achievements...).
        // Two things NGUI's UIDraggablePanel gave for free that UI Toolkit's ScrollView does not:
        //  1. drag the CONTENT AREA to scroll, with a MOUSE as well as touch — UI Toolkit only
        //     drag-scrolls on touch, and on desktop expects mouse wheel / scrollbar drag;
        //  2. a single, thin scrollbar (the thin styling is in common.uss; visibility is set here).
        // Both are wired for every .ngui-scrollview when a view loads, so no panel repeats it.

        // Return a list's scroll position to the top.
        //
        // Exists because a filtered list that keeps its old offset reads as EMPTY: switch the store
        // from ALL (30 rows) to UPGRADES (3) while scrolled down and the three rows are above the
        // viewport, so the screen looks broken rather than filtered. The legacy path called
        // RepositionListScroll(0) for exactly this.
        //
        // Smooth, not a jump: the rebuild is already instant, and snapping the offset on top of
        // that reads as a glitch. Eased over ~0.22s on the panel's own scheduler, and any drag
        // the player starts mid-glide cancels it (ScrollDrag writes scrollOffset directly, and
        // this stops as soon as it sees the offset move somewhere it did not put it).
        public void ScrollToTop(UIRef r, bool smooth = true) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            ScrollView sv = el as ScrollView ?? el.Q<ScrollView>();

            if (sv == null) {
                return;
            }

            float from = sv.scrollOffset.y;

            if (from <= 0.5f) {
                return;
            }

            if (!smooth) {
                sv.scrollOffset = new Vector2(sv.scrollOffset.x, 0f);
                return;
            }

            const float duration = 0.22f;
            float elapsed = 0f;
            float last = from;

            IVisualElementScheduledItem item = null;

            item = sv.schedule.Execute(() => {

                // Someone else moved it (a drag, or another reset) — yield rather than fight.
                if (Mathf.Abs(sv.scrollOffset.y - last) > 0.5f) {
                    item.Pause();
                    return;
                }

                elapsed += 0.016f;

                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t);           // ease-out quad
                float y = Mathf.Lerp(from, 0f, eased);

                sv.scrollOffset = new Vector2(sv.scrollOffset.x, y);
                last = sv.scrollOffset.y;

                if (t >= 1f) {
                    item.Pause();
                }

            }).Every(16);
        }

        // LIST WINDOW (paging)
        //
        // For lists whose rows carry something expensive to load (a rendered thumbnail, a remote
        // image): the caller loads only rows in or near the viewport and drops the rest as the
        // player scrolls. Rows are tested by their OWN bounds against the ScrollView viewport, so a
        // wrapping grid works the same as a column. A row that has not been laid out yet (the
        // frame it was built, or a hidden view) is never in view — nothing loads behind a closed
        // panel. Appends row names in child order (top to bottom), so the visible rows come first
        // when the caller asks for margin 0 before a wider margin.
        public void ListItemsInView(UIRef view, string listName, float marginViewports, List<string> into) {

            if (into == null) {
                return;
            }

            VisualElement content = ListContent(view, listName);
            ScrollView sv = ListScrollView(view, listName);

            if (content == null || sv == null || sv.panel == null) {
                return;
            }

            Rect port = sv.contentViewport.worldBound;

            if (float.IsNaN(port.height) || port.height <= 0f) {
                return;
            }

            float margin = port.height * Mathf.Max(0f, marginViewports);
            float top = port.yMin - margin;
            float bottom = port.yMax + margin;

            for (int i = 0; i < content.childCount; i++) {

                VisualElement row = content[i];

                if (row.ClassListContains("list-item-template")
                        || row.resolvedStyle.display == DisplayStyle.None) {
                    continue;
                }

                Rect r = row.worldBound;

                if (float.IsNaN(r.height) || r.height <= 0f) {
                    continue;
                }

                if (r.yMax >= top && r.yMin <= bottom) {
                    into.Add(row.name);
                }
            }
        }

        // Calls `changed` when the list scrolls, or its rows / viewport are laid out or resized
        // (rows built this frame get bounds a frame later; a filter swap or a reopen re-lays them).
        // Returns the unregister action — call it before the view is freed: toolkit elements are
        // recycled, and a handler left on one would fire for another view's list.
        public Action OnListWindowChanged(UIRef view, string listName, Action changed) {

            ScrollView sv = ListScrollView(view, listName);

            if (sv == null || changed == null) {
                return null;
            }

            EventCallback<ChangeEvent<float>> onScroll = e => changed();
            EventCallback<GeometryChangedEvent> onGeometry = e => changed();

            VisualElement content = sv.contentContainer;
            VisualElement port = sv.contentViewport;

            sv.verticalScroller.slider.RegisterValueChangedCallback(onScroll);
            content.RegisterCallback(onGeometry);
            port.RegisterCallback(onGeometry);

            return () => {
                sv.verticalScroller.slider.UnregisterValueChangedCallback(onScroll);
                content.UnregisterCallback(onGeometry);
                port.UnregisterCallback(onGeometry);
            };
        }

        // Undo SetImageTexture: back to whatever the element's classes style (a placeholder, or
        // nothing), for a row whose texture was released.
        public void ClearImageTexture(UIRef r) {

            VisualElement el = El(r);

            if (el == null) {
                return;
            }

            el.style.backgroundImage = StyleKeyword.Null;
            el.style.unityBackgroundImageTintColor = StyleKeyword.Null;
            el.style.backgroundSize = StyleKeyword.Null;
        }

        // Add (on) or remove a USS class: state styling that a data-driven view cannot declare up
        // front (a selected tab, a dimmed row, a per-row icon sprite class).
        public void SetClass(UIRef r, string className, bool on) {

            VisualElement el = El(r);

            if (el == null || string.IsNullOrEmpty(className)) {
                return;
            }

            el.EnableInClassList(className, on);
        }

        private ScrollView ListScrollView(UIRef view, string listName) {

            VisualElement root = El(view);

            if (root == null) {
                return null;
            }

            VisualElement listEl = root.name == listName ? root : root.Q(listName);

            if (listEl == null) {
                return null;
            }

            return listEl as ScrollView ?? listEl.Q<ScrollView>() ?? listEl.GetFirstAncestorOfType<ScrollView>();
        }

        private static void ConfigureScrollViews(VisualElement root) {

            if (root == null) {
                return;
            }

            root.Query<ScrollView>(className: "ngui-scrollview").ForEach(WireScrollView);
        }

        // Layout wrappers must not block pointer input. The converter emits full-bleed
        // (inset:0) container elements; if they stayed pickable, panel.Pick would return one of
        // them everywhere the panel's root spans — including the transparent margin over the
        // always-on NGUI header — so the click-through guard would block the NGUI back button.
        // Making containers ignore-picking means only real widgets (backer, labels, buttons)
        // register as "over UI", and taps on the panel's transparent areas fall through to NGUI.
        private static void ConfigurePicking(VisualElement root) {

            if (root == null) {
                return;
            }

            if (root.ClassListContains("ngui-container") || root.ClassListContains("ngui-root")) {
                root.pickingMode = PickingMode.Ignore;
            }

            root.Query<VisualElement>(className: "ngui-container").ForEach(
                e => e.pickingMode = PickingMode.Ignore);
        }

        private static void WireScrollView(ScrollView sv) {

            sv.mode = ScrollViewMode.Vertical;
            sv.touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic;
            // Auto shows the bar only when content overflows; ScrollDrag then fades it in on
            // scroll and out when idle (like a mobile scroller).
            sv.verticalScrollerVisibility = ScrollerVisibility.Auto;
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;

            new ScrollDrag(sv);
        }

        // Pointer-drag-to-scroll for both mouse and touch, with momentum and an auto-hide bar.
        // NGUI's UIDraggablePanel had all three; UI Toolkit's ScrollView has none for mouse.
        private class ScrollDrag {

            private const float threshold = 6f;       // px of drag before we take over (clicks survive)
            private const float tickDt = 0.016f;      // scheduler tick ~60Hz
            private const float decayPerTick = 0.93f; // momentum falloff per tick (~0.1s half-life)
            private const float minVelocity = 30f;    // px/s: below this the flick stops
            private const float idleHideSeconds = 0.8f;

            private readonly ScrollView sv;
            private readonly Scroller scroller;

            private bool active;
            private bool capturing;
            private float startY;
            private float startOffsetY;
            private int pointerId;

            private float velocity;       // px/s of scrollOffset (the flick)
            private float lastPointerY;
            private float lastMoveTime;
            private bool barShown;
            private float lastActivity;   // Time.unscaledTime of last scroll movement

            public ScrollDrag(ScrollView sv) {

                this.sv = sv;
                this.scroller = sv.verticalScroller;

                VisualElement viewport = sv.contentViewport;
                viewport.RegisterCallback<PointerDownEvent>(OnDown);
                viewport.RegisterCallback<PointerMoveEvent>(OnMove);
                viewport.RegisterCallback<PointerUpEvent>(OnUp);
                viewport.RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut);

                // One ticker drives both momentum decay and the idle-hide fade.
                sv.schedule.Execute(Tick).Every(16);

                SetBar(false);
                lastActivity = -999f;
            }

            private float MaxOffset() {
                float range = sv.contentContainer.resolvedStyle.height
                            - sv.contentViewport.resolvedStyle.height;
                return range > 0f ? range : 0f;
            }

            private void SetBar(bool show) {

                if (barShown == show || scroller == null) {
                    return;
                }

                barShown = show;
                // Opacity fade (common.uss puts a transition on the scroller). Auto still manages
                // display based on overflow; we only animate opacity within that.
                scroller.style.opacity = show ? 1f : 0f;
            }

            private void OnDown(PointerDownEvent e) {
                active = true;
                capturing = false;
                velocity = 0f;
                startY = e.position.y;
                lastPointerY = e.position.y;
                lastMoveTime = Time.unscaledTime;
                startOffsetY = sv.scrollOffset.y;
                pointerId = e.pointerId;
            }

            private void OnMove(PointerMoveEvent e) {

                if (!active) {
                    return;
                }

                float dy = e.position.y - startY;

                if (!capturing) {

                    if (Mathf.Abs(dy) < threshold) {
                        return;
                    }

                    capturing = true;
                    sv.contentViewport.CapturePointer(pointerId);
                }

                float newOffset = Mathf.Clamp(startOffsetY - dy, 0f, MaxOffset());
                sv.scrollOffset = new Vector2(sv.scrollOffset.x, newOffset);

                // Scroll velocity from this move's pointer motion over the REAL elapsed time
                // (PointerMove fires at variable intervals, so a fixed dt would distort the flick).
                // Drag content up => scroll down, hence the negation. Smoothed so one jittery frame
                // doesn't dominate the release velocity.
                float now = Time.unscaledTime;
                float dt = now - lastMoveTime;
                if (dt > 0.0001f) {
                    float instant = -(e.position.y - lastPointerY) / dt;
                    velocity = Mathf.Lerp(velocity, instant, 0.6f);
                }
                lastPointerY = e.position.y;
                lastMoveTime = now;

                lastActivity = now;
                SetBar(true);
                e.StopPropagation();
            }

            private void OnUp(PointerUpEvent e) {

                active = false;

                if (capturing && sv.contentViewport.HasPointerCapture(pointerId)) {
                    sv.contentViewport.ReleasePointer(pointerId);
                }

                capturing = false;
                // velocity carries into Tick -> the flick/swoosh.
            }

            private void OnCaptureOut(PointerCaptureOutEvent e) {
                active = false;
                capturing = false;
            }

            private void Tick() {

                // Momentum: keep scrolling after release, decaying to a stop.
                if (!active && Mathf.Abs(velocity) > minVelocity) {

                    float offset = sv.scrollOffset.y + velocity * tickDt;
                    float max = MaxOffset();

                    if (offset <= 0f || offset >= max) {
                        velocity = 0f;   // hit an edge, stop
                    }

                    sv.scrollOffset = new Vector2(sv.scrollOffset.x, Mathf.Clamp(offset, 0f, max));
                    velocity *= decayPerTick;
                    lastActivity = Time.unscaledTime;
                    SetBar(true);
                }
                else if (Mathf.Abs(velocity) <= minVelocity) {
                    velocity = 0f;
                }

                // Auto-hide: fade the bar out once nothing has scrolled for a moment.
                if (!active && velocity == 0f
                        && Time.unscaledTime - lastActivity > idleHideSeconds) {
                    SetBar(false);
                }
            }
        }

        // LOCALIZATION
        //
        // The UIUtil.SetLabelLocalized bridge. UIUtil.cs must never reference
        // UnityEngine.UIElements directly, so it dispatches here only when the resolved backend
        // actually IS the toolkit one (the same "cast IUIBackend to the concrete toolkit type"
        // pattern ScrollToTop already uses) instead of touching UIToolkitLocalization.Register
        // (which takes a VisualElement) itself.
        public void RegisterLocalizedLabel(UIRef r, string key, object[] args) {

            VisualElement el = El(r);

            if (el == null || string.IsNullOrEmpty(key)) {
                return;
            }

            // Writes the element directly, NOT through SetLabelValue: SetLabelValue releases the
            // binding (a game write), so routing the re-apply through it would release this
            // binding on its first language change.
            UIToolkitLocalization.Register(el, key, val => {
                TextElement t = El(r) as TextElement;
                if (t != null) {
                    t.text = val;
                }
            }, args);
        }

        // POINTER / EVENT SOURCE

        public int currentPointerId {
            get {
                return _currentPointerId;
            }
        }

        // The coexistence guard: NGUI's UICamera.Raycast early-outs on this so a tap that lands
        // on a migrated Toolkit panel never also reaches an NGUI collider behind it. Picks that
        // land on a root itself are ignored — the transparent root must let gameplay taps fall
        // through, or the whole screen becomes a click blocker.
        public bool IsPointerOver(Vector2 screenPos) {

            for (int i = 0; i < roots.Count; i++) {

                VisualElement root = roots[i];

                if (root == null || root.panel == null) {
                    continue;
                }

                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(
                    root.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));

                VisualElement picked = root.panel.Pick(panelPos);

                if (picked != null && picked != root) {
                    return true;
                }
            }

            return false;
        }
    }

    // LOCALIZATION registry for the toolkit path. Static, not per-instance: it is fed from three
    // places (LoadView's UXML branch above, BittyToolkitBuilder.ApplyLoc for the bitty branch,
    // and UIToolkitBackend.RegisterLocalizedLabel for UIUtil.SetLabelLocalized), and all three
    // need to react to the same GameLocalizationService.LanguageChanged.
    //
    // The apply step is a caller-supplied delegate rather than an assumed TextElement cast, so
    // a non-TextElement control with a text-like property (Toggle.text is not a TextElement)
    // re-localizes exactly the same way a Label does.
    //
    // Lives in this file because it names UnityEngine.UIElements types -- same reasoning as
    // BittyToolkitBuilder living alongside UIToolkitBackend rather than in a separate file.
    public static class UIToolkitLocalization {

        private class Binding {
            public string key;
            public object[] args;
            public Action<string> setText;
            public string appliedCode;
            public bool attachHooked;
            public bool released;
        }

        // Only ATTACHED elements live here. A detached one is swept out so the static map never
        // pins a torn-down view's whole tree in memory; its own AttachToPanelEvent callback (owned
        // by the element, so it dies with it) re-adds it and catches up a missed language change
        // if a cached view is re-attached later.
        private static readonly Dictionary<VisualElement, Binding> _bound =
            new Dictionary<VisualElement, Binding>();

        private const int sweepEvery = 128;
        private static int _registersSinceSweep;

        private static bool _subscribed;

        private static void EnsureSubscribed() {

            if (_subscribed) {
                return;
            }

            _subscribed = true;
            GameLocalizationService.LanguageChanged += OnLanguageChanged;
        }

        // Registers an element for re-application on language change. Callers set the
        // element's text themselves before calling this -- Register does not resolve.
        public static void Register(
                VisualElement element, string key, Action<string> setText, params object[] args) {

            if (element == null || string.IsNullOrEmpty(key) || setText == null) {
                return;
            }

            EnsureSubscribed();

            Binding b;

            if (!_bound.TryGetValue(element, out b)) {
                b = new Binding();
            }

            b.key = key;
            b.args = args;
            b.setText = setText;
            b.appliedCode = L10n.CurrentCode;

            _bound[element] = b;

            if (!b.attachHooked) {
                b.attachHooked = true;
                element.RegisterCallback<AttachToPanelEvent>(evt => OnAttach(element, b));
            }

            if (++_registersSinceSweep >= sweepEvery) {
                _registersSinceSweep = 0;
                SweepDetached();
            }

            TagLocale(element);
        }

        // Drops an element's binding so a language change no longer rewrites it -- called when game
        // code writes the label itself (UIToolkitBackend.SetLabelValue). The element's attach
        // callback outlives the removal, so the binding is flagged too and OnAttach ignores it.
        public static void Release(VisualElement element) {

            Binding b;

            if (element == null || !_bound.TryGetValue(element, out b)) {
                return;
            }

            b.released = true;
            _bound.Remove(element);
        }

        private static void OnAttach(VisualElement element, Binding b) {

            if (b.released) {
                return;
            }

            _bound[element] = b;

            if (b.appliedCode != L10n.CurrentCode) {
                Apply(b);
            }

            TagLocale(element);
        }

        private static void Apply(Binding b) {

            b.setText(
                (b.args != null && b.args.Length > 0)
                    ? L10n.Tr(b.key, b.args)
                    : L10n.Tr(b.key));

            b.appliedCode = L10n.CurrentCode;
        }

        private static readonly List<VisualElement> _doomed = new List<VisualElement>();

        private static void SweepDetached() {

            _doomed.Clear();

            foreach (KeyValuePair<VisualElement, Binding> kv in _bound) {
                if (kv.Key.panel == null) {
                    _doomed.Add(kv.Key);
                }
            }

            for (int i = 0; i < _doomed.Count; i++) {
                _bound.Remove(_doomed[i]);
            }

            _doomed.Clear();
        }

        // Walks a just-instantiated subtree (a UXML view, typically) for any TextElement whose
        // text is a literal "@loc:key" marker -- the form an author types straight into a
        // Label/Button's text field in the UXML asset -- resolves it through L10n, and
        // registers it. A bitty-built tree has nothing left to find here: BittyToolkitBuilder's
        // ApplyLoc already resolved + registered its text at Build() time, so this is a safe
        // no-op on it.
        public static void ScanAndLocalize(VisualElement root) {

            if (root == null) {
                return;
            }

            root.Query<TextElement>().ForEach(ApplyIfLocalized);

            TextElement rootText = root as TextElement;

            if (rootText != null) {
                ApplyIfLocalized(rootText);
            }
        }

        private static void ApplyIfLocalized(TextElement te) {

            if (te == null || string.IsNullOrEmpty(te.text) || !BittySchema.IsLocalized(te.text)) {
                return;
            }

            string key = BittySchema.LocKey(te.text);

            te.text = L10n.Tr(key);
            Register(te, key, val => te.text = val);
        }

        private static void OnLanguageChanged(string code) {

            // A VisualElement is not a UnityEngine.Object -- el.panel is the real "still
            // attached" signal. Detached ones are dropped; OnAttach re-applies them on return.
            SweepDetached();

            foreach (KeyValuePair<VisualElement, Binding> kv in _bound) {
                Apply(kv.Value);
                TagLocale(kv.Key);
            }
        }

        // Locale classes on each panel's visualTree: "loc-<code>", plus "loc-cjk" for the
        // scripts without spaces (ja, zh-*). USS can then scope a rule to a locale, e.g.
        // `.loc-cjk .body { -unity-text-auto-size: none; }` -- in 6000.5.2f1 best-fit on a
        // WRAPPED paragraph breaks CJK only at punctuation and runs past its box, while
        // one-line best-fit is fine. Keyed on the visualTree so every view on the panel,
        // whichever path built it, inherits the class.
        private static string _tagCode;
        private static string _tagClass;
        private static bool _tagCjk;

        public const string cjkClass = "loc-cjk";

        private static void TagLocale(VisualElement element) {

            IPanel p = element != null ? element.panel : null;

            if (p == null || p.visualTree == null) {
                return;
            }

            string code = L10n.CurrentCode;

            if (string.IsNullOrEmpty(code)) {
                return;
            }

            if (code != _tagCode) {
                _tagCode = code;
                _tagClass = "loc-" + code;
                _tagCjk = code == "ja" || code.StartsWith("zh", StringComparison.Ordinal);
            }

            VisualElement tree = p.visualTree;

            if (tree.ClassListContains(_tagClass)) {
                return;
            }

            // Drop whatever locale this tree carried before; a tree is tagged once per change.
            List<string> stale = null;

            foreach (string c in tree.GetClasses()) {
                if (c.StartsWith("loc-", StringComparison.Ordinal)) {
                    (stale ?? (stale = new List<string>())).Add(c);
                }
            }

            if (stale != null) {
                for (int i = 0; i < stale.Count; i++) {
                    tree.RemoveFromClassList(stale[i]);
                }
            }

            tree.AddToClassList(_tagClass);
            tree.EnableInClassList(cjkClass, _tagCjk);
        }
    }
}
