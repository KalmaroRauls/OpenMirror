using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OpenMirror
{
    /// <summary>
    /// One control the compact toolbar can host. Kept in one table so the same action
    /// is described once and reused by both the full toolbar and the compact bar.
    /// </summary>
    internal sealed class CompactAction
    {
        public string Id = "";
        public string Label = "";       // short text used when icons are off
        public string IconId = "";      // key into ToolbarIcons
        public string Tooltip = "";
        public bool Always;             // never offered in the chooser (Full view, Buttons...)
        public EventHandler Invoke;
    }

    /// <summary>
    /// Chooser for the compact toolbar: tick the controls that should survive compact
    /// view, and choose icons or text. Writes straight into the AppSettings it is given.
    /// </summary>
    internal sealed class CompactButtonsForm : Form
    {
        private readonly List<CompactAction> _actions;
        private readonly AppSettings _settings;
        private CheckedListBox _list;
        private CheckBox _iconsCheck;

        public CompactButtonsForm(List<CompactAction> actions, AppSettings settings)
        {
            _actions = actions;
            _settings = settings;

            Text = "OpenMirror - compact toolbar";
            Icon = AppIcon.Value;
            Width = 388;
            Height = 452;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;

            Label info = new Label();
            info.AutoSize = true;
            info.Location = new Point(12, 10);
            info.Text = "Tick the controls that stay visible in compact view (Ctrl+M).\n" +
                        "Full view and Buttons... are always shown.";
            Controls.Add(info);

            _list = new CheckedListBox();
            _list.CheckOnClick = true;
            _list.Location = new Point(12, 50);
            _list.Size = new Size(348, 300);
            Controls.Add(_list);
            foreach (CompactAction action in actions)
            {
                int index = _list.Items.Add(action.Label);
                _list.SetItemChecked(index, settings.Compact.Contains(action.Id));
            }

            _iconsCheck = new CheckBox();
            _iconsCheck.Text = "Show as icons (takes less space)";
            _iconsCheck.Location = new Point(12, 358);
            _iconsCheck.Width = 348;
            _iconsCheck.Checked = settings.Icons;
            Controls.Add(_iconsCheck);

            Button ok = new Button();
            ok.Text = "OK";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(202, 386);
            ok.Width = 74;
            ok.Click += delegate { Apply(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(286, 386);
            cancel.Width = 74;
            Controls.Add(cancel);
        }

        private void Apply()
        {
            List<string> chosen = new List<string>();
            for (int i = 0; i < _actions.Count; i++)
            {
                if (_list.GetItemChecked(i)) { chosen.Add(_actions[i].Id); }
            }
            _settings.Compact = chosen;
            _settings.Icons = _iconsCheck.Checked;
        }
    }
}
