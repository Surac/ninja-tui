// The members every control shares with the Control class of Windows Forms: Text, Tag, TabIndex, TabStop, Parent and
// the events Click, MouseDown, KeyDown, Enter, Leave, Validating, TextChanged, EnabledChanged and VisibleChanged, each
// raised by a protected virtual On... method. The events of the value controls (ValueChanged, CheckedChanged,
// SelectedIndexChanged) are declared by those controls.
using System;
using System.ComponentModel;

namespace NjTui {

    public partial class Control {
        string _text = "";
        bool _enabled = true, _visible = true;

        /// <summary>The caption or content of the control; setting another text raises TextChanged.</summary>
        public virtual string Text {
            get { return _text; }
            set {
                if (_text != value) {
                    _text = value;
                    OnTextChanged();
                }
            }
        }

        /// <summary>Anything the program wants to keep with the control.</summary>
        public object Tag { get; set; }
        /// <summary>The place in the Tab order: lower first, equal ones in the order they were added.</summary>
        public int TabIndex { get; set; }
        /// <summary>Tab stops here (a click focuses the control also without).</summary>
        public bool TabStop { get; set; } = true;
        /// <summary>Taking the focus from another control validates that one first (false: a Cancel or Help button).</summary>
        public bool CausesValidation { get; set; } = true;

        /// <summary>A control that is not enabled is drawn grey and takes no focus, keys, mouse or hot letter.</summary>
        public bool Enabled {
            get { return _enabled; }
            set {
                if (_enabled != value) {
                    _enabled = value;
                    OnEnabledChanged();
                }
            }
        }

        /// <summary>A control that is not visible is not drawn and takes no focus, keys, mouse or hot letter.</summary>
        public bool Visible {
            get { return _visible; }
            set {
                if (_visible != value) {
                    _visible = value;
                    OnVisibleChanged();
                }
            }
        }

        /// <summary>A left click on the control; a button, link or switch: it was used, by mouse or keys.</summary>
        public event EventHandler Click;
        /// <summary>A mouse button went down on the control.</summary>
        public event EventHandler<KeyEvent> MouseDown;
        /// <summary>A key is about to reach the focused control; set Handled to use it up.</summary>
        public event EventHandler<KeyEvent> KeyDown;
        /// <summary>The control got the focus.</summary>
        public event EventHandler Enter;
        /// <summary>The focus is leaving the control.</summary>
        public event EventHandler Leave;
        /// <summary>After Leave: set Cancel to keep the focus here (the value is not right yet).</summary>
        public event CancelEventHandler Validating;
        /// <summary>Text is another one.</summary>
        public event EventHandler TextChanged;
        /// <summary>Enabled is another one.</summary>
        public event EventHandler EnabledChanged;
        /// <summary>Visible is another one.</summary>
        public event EventHandler VisibleChanged;

        /// <summary>The menu for a right click at a screen cell; null when the control has none there.</summary>
        public virtual Menu MenuAt(int x, int y) {
            return null;
        }

        /// <summary>True for controls that raise Click themselves when they are used.</summary>
        internal virtual bool ClicksItself {
            get { return false; }
        }

        /// <summary>True when something is subscribed to Click.</summary>
        internal bool HasClick {
            get { return Click != null; }
        }

        /// <summary>True when something is subscribed to TextChanged.</summary>
        internal bool HasTextChanged {
            get { return TextChanged != null; }
        }

        /// <summary>Raises Click.</summary>
        protected virtual void OnClick() {
            if (Click != null) {
                Click(this, EventArgs.Empty);
            }
        }

        /// <summary>Raises MouseDown.</summary>
        protected virtual void OnMouseDown(KeyEvent e) {
            if (MouseDown != null) {
                MouseDown(this, e);
            }
        }

        /// <summary>Raises KeyDown.</summary>
        protected virtual void OnKeyDown(KeyEvent e) {
            if (KeyDown != null) {
                KeyDown(this, e);
            }
        }

        /// <summary>Raises Enter.</summary>
        protected internal virtual void OnEnterFocus() {
            if (Enter != null) {
                Enter(this, EventArgs.Empty);
            }
        }

        /// <summary>Raises Leave.</summary>
        protected internal virtual void OnLeaveFocus() {
            if (Leave != null) {
                Leave(this, EventArgs.Empty);
            }
        }

        /// <summary>Raises Validating.</summary>
        protected internal virtual void OnValidating(CancelEventArgs e) {
            if (Validating != null) {
                Validating(this, e);
            }
        }

        /// <summary>Raises TextChanged.</summary>
        protected virtual void OnTextChanged() {
            if (TextChanged != null) {
                TextChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Raises EnabledChanged.</summary>
        protected virtual void OnEnabledChanged() {
            if (EnabledChanged != null) {
                EnabledChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Raises VisibleChanged.</summary>
        protected virtual void OnVisibleChanged() {
            if (VisibleChanged != null) {
                VisibleChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>A key for the focused control: KeyDown first, then the control's own keys.</summary>
        internal bool KeyInput(KeyEvent e) {
            e.Handled = false;
            OnKeyDown(e);
            return e.Handled || OnKey(e);
        }

        /// <summary>A mouse event for the control: MouseDown, the control's own mouse, Click.</summary>
        internal bool MouseInput(KeyEvent e) {
            bool press = e.Mouse == MouseKind.Press && Bounds.Contains(e.X, e.Y);
            if (press) {
                OnMouseDown(e);
            }
            bool used = OnMouse(e);
            if (press && e.Button == 0 && !ClicksItself) {
                OnClick();
            }
            return used;
        }
    }
}
