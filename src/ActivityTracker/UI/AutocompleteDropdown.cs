using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Non-activating autocomplete popup built on ToolStripDropDown so it never
    /// steals focus from the TextBox. All keyboard navigation is driven externally
    /// via SelectNext / SelectPrev / AcceptSelected.
    /// </summary>
    public class AutocompleteDropdown : IDisposable
    {
#nullable enable

        private const int ItemHeight = 28;
        private const int MaxVisibleItems = 6;
        private const int DropdownWidth = 320;
        private const int HeaderHeight = 31;   // "No matching argument — try:" row (spec)

        // We host a single ToolStripControlHost wrapping a custom-drawn ListBox
        // inside a ToolStripDropDown so that the popup is truly non-activating.
        private readonly ToolStripDropDown _popup;
        private readonly ListBox _listBox;
        private readonly Panel _headerPanel;
        private readonly ToolStripControlHost _headerHost;
        private int _selectedIndex = -1;
        private bool _disposed = false;

        public event Action<AutocompleteSuggestion>? SuggestionSelected;

        public AutocompleteDropdown()
        {
            // --- inner ListBox (owner-drawn, no tab-stop, no focus) ---------------
            _listBox = new ListBox
            {
                Font = AppFonts.Body,
                ForeColor = UiStyle.TextPrimary,
                BackColor = UiStyle.CardBackground,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = ItemHeight,
                TabStop = false,
                Width = DropdownWidth,
                Height = ItemHeight  // resized dynamically
            };

            _listBox.DrawItem += OnDrawItem;
            _listBox.MouseClick += OnMouseClick;

            // --- wrap in a ToolStripControlHost so we can host it in the popup ----
            var host = new ToolStripControlHost(_listBox)
            {
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                AutoSize = false,
                Width = DropdownWidth
            };

            // --- optional header row ("No matching argument — try:") -----------
            _headerPanel = new Panel
            {
                Width = DropdownWidth,
                Height = HeaderHeight,
                BackColor = UiStyle.CardBackground,
                Visible = false
            };
            _headerPanel.Controls.Add(new Label
            {
                Text = "No matching argument — try:",
                Font = AppFonts.Get(9.5f),
                ForeColor = UiStyle.TextSecondary,
                Location = new Point(12, 9),
                Size = new Size(DropdownWidth - 24, 14),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = UiStyle.CardBackground
            });
            _headerPanel.Paint += (s, e) =>
            {
                using var pen = new Pen(UiStyle.Divider, 1);
                e.Graphics.DrawLine(pen, 0, _headerPanel.Height - 1, _headerPanel.Width, _headerPanel.Height - 1);
            };
            _headerHost = new ToolStripControlHost(_headerPanel)
            {
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                AutoSize = false,
                Width = DropdownWidth,
                Height = HeaderHeight
            };

            // --- the actual non-activating popup ----------------------------------
            _popup = new ToolStripDropDown
            {
                Padding = Padding.Empty,
                AutoSize = false,
                DropShadowEnabled = true,
                AutoClose = false,   // we manage visibility ourselves
                BackColor = UiStyle.CardBackground
            };
            _popup.Items.Add(_headerHost);   // index 0 — collapsed when unused
            _popup.Items.Add(host);          // index 1

            UiStyle.ThemeChanged += OnThemeChanged;
        }

        private void OnThemeChanged()
        {
            _listBox.ForeColor = UiStyle.TextPrimary;
            _listBox.BackColor = UiStyle.CardBackground;
            _popup.BackColor = UiStyle.CardBackground;
            _headerPanel.BackColor = UiStyle.CardBackground;
            foreach (Control c in _headerPanel.Controls)
                c.BackColor = UiStyle.CardBackground;
            _listBox.Invalidate();
            _headerPanel.Invalidate();
        }

        private Control? _ownerControl;

        public bool Visible => _popup.Visible;

        /// <summary>Set the TextBox that owns this dropdown (used to anchor the popup correctly).</summary>
        public void SetOwner(Control owner)
        {
            _ownerControl = owner;

            void Gone(object? s, EventArgs e) => Hide();

            // Input disposed, hidden, or its handle destroyed -> popup goes too
            owner.Disposed += Gone;
            owner.HandleDestroyed += Gone;
            owner.VisibleChanged += Gone;

            var form = owner.FindForm();
            if (form != null)
            {
                form.LocationChanged += Gone;                 // slide animation / moving the window
                form.FormClosing += (s, e) => Hide();
                form.VisibleChanged += Gone;
            }
        }
        public void ShowSuggestions(List<AutocompleteSuggestion> suggestions, Point screenPosition,
            bool showNoMatchHeader = false)
        {
            if (_ownerControl == null || _ownerControl.IsDisposed ||
                !_ownerControl.IsHandleCreated || !_ownerControl.Visible)
            {
                Hide();
                return;
            }

            _listBox.Items.Clear();
            foreach (var s in suggestions)
                _listBox.Items.Add(s);

            // Start with no selection — user must press ↓ to enter navigation
            _selectedIndex = -1;
            _listBox.SelectedIndex = -1;

            int visibleItems = Math.Min(suggestions.Count, MaxVisibleItems);
            int listHeight = visibleItems * ItemHeight;
            int headerH = showNoMatchHeader ? HeaderHeight : 0;

            _headerPanel.Visible = showNoMatchHeader;
            _headerHost.Visible = showNoMatchHeader;

            _listBox.Width = DropdownWidth;
            _listBox.Height = listHeight;

            // Update host and popup sizes
            var host = (ToolStripControlHost)_popup.Items[1];
            host.Size = new Size(DropdownWidth, listHeight);
            _popup.Width = DropdownWidth;
            _popup.Height = headerH + listHeight;

            // Show at screen position without activating the owner form
            if (_ownerControl is { IsDisposed: false })
            {
                // Anchor to the control — ToolStripDropDown.Show(control, point) is non-activating
                var localPt = _ownerControl.PointToClient(screenPosition);
                _popup.Show(_ownerControl, localPt);
            }
            else
            {
                _popup.Show(screenPosition);
            }
        }


        public void Hide()
        {
            if (_disposed) return;
            _popup.Close(ToolStripDropDownCloseReason.CloseCalled);   // more reliable than Hide() on a dropdown
            _listBox.Items.Clear();
            _selectedIndex = -1;
        }

        /// <summary>Move highlight down one row.</summary>
        public bool SelectNext()
        {
            if (!_popup.Visible) return false;
            int next = _selectedIndex + 1;
            if (next < _listBox.Items.Count)
            {
                _selectedIndex = next;
                _listBox.SelectedIndex = next;
            }
            return true;
        }

        /// <summary>Move highlight up one row.</summary>
        public bool SelectPrev()
        {
            if (!_popup.Visible) return false;
            int prev = _selectedIndex - 1;
            if (prev >= 0)
            {
                _selectedIndex = prev;
                _listBox.SelectedIndex = prev;
            }
            return true;
        }

        /// <summary>Accept the currently highlighted item. Returns true if one was accepted.</summary>
        public bool AcceptSelected()
        {
            if (!_popup.Visible || _selectedIndex < 0 || _selectedIndex >= _listBox.Items.Count)
                return false;

            var suggestion = (AutocompleteSuggestion)_listBox.Items[_selectedIndex];
            Hide();
            SuggestionSelected?.Invoke(suggestion);
            return true;
        }

        /// <summary>True when the dropdown is visible and an item is highlighted.</summary>
        public bool HasSelection => _popup.Visible && _selectedIndex >= 0;

        // ── Drawing ───────────────────────────────────────────────────────────────

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _listBox.Items.Count) return;

            var suggestion = (AutocompleteSuggestion)_listBox.Items[e.Index];

            bool isSelected = _selectedIndex == e.Index;

            // Background
            using var bgBrush = new SolidBrush(isSelected ? UiStyle.HoverBackground : UiStyle.CardBackground);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            // Main text
            using var textBrush = new SolidBrush(isSelected ? UiStyle.HoverText : UiStyle.TextPrimary);
            using var descBrush = new SolidBrush(UiStyle.TextSecondary);
            var font = AppFonts.Body;
            var descFont = AppFonts.Caption;

            var textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 2,
                                         e.Bounds.Width - 16, e.Bounds.Height - 4);
            e.Graphics.DrawString(suggestion.Text, font, textBrush, textRect);

            // Description (right of main text)
            if (!string.IsNullOrEmpty(suggestion.Description))
            {
                var textSize = e.Graphics.MeasureString(suggestion.Text, font);
                int descX = textRect.X + (int)textSize.Width + 6;
                var descRect = new Rectangle(descX, textRect.Y,
                                             Math.Max(0, textRect.Width - (int)textSize.Width - 6),
                                             textRect.Height);
                e.Graphics.DrawString($"- {suggestion.Description}", descFont, descBrush, descRect);
            }
        }

        private void OnMouseClick(object? sender, MouseEventArgs e)
        {
            int idx = _listBox.IndexFromPoint(e.Location);
            if (idx < 0) return;

            var suggestion = (AutocompleteSuggestion)_listBox.Items[idx];
            Hide();
            SuggestionSelected?.Invoke(suggestion);
        }

        // ── Disposal ──────────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UiStyle.ThemeChanged -= OnThemeChanged;
            _popup.Dispose();
            _listBox.Dispose();
        }
    }
}