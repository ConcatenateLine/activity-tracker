#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ActivityTracker.UI
{
    /// <summary>
    /// Non-activating autocomplete popup built on ToolStripDropDown so it never
    /// steals focus from the TextBox. Styled to the page-05 Doop spec: rounded
    /// card with a 1px border and soft shadow, 320px command popup / 300px
    /// no-match popup with a "No matching argument — try:" header.
    /// All keyboard navigation is driven externally via SelectNext / SelectPrev /
    /// AcceptSelected.
    /// </summary>
    public class AutocompleteDropdown : IDisposable
    {
        private const int NormalWidth = 320;
        private const int NoMatchWidth = 300;
        private const int NormalItemHeight = 28;
        private const int NoMatchItemHeight = 26;
        private const int HeaderHeight = 31;   // "No matching argument — try:" row (spec)
        private const int CornerRadius = 8;
        private const int MaxVisibleItems = 6;
        private const int NormalPaddingX = 8;
        private const int NoMatchPaddingX = 10;
        private const int HeaderPaddingX = 12;
        private const int DescriptionGap = 6;

        private readonly AutocompletePopup _popup;
        private readonly AutocompleteContent _content;
        private readonly ToolStripControlHost _host;
        private List<AutocompleteSuggestion> _suggestions = new();
        private int _selectedIndex = -1;
        private bool _disposed = false;

        public event Action<AutocompleteSuggestion>? SuggestionSelected;

        public AutocompleteDropdown()
        {
            // One transparent, owner-drawn content surface inside the popup: the
            // popup renderer supplies the rounded card + border, so child controls
            // never paint square corners over it.
            _content = new AutocompleteContent();
            _content.SuggestionClicked += OnSuggestionClicked;

            _host = new ToolStripControlHost(_content)
            {
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                AutoSize = false,
                BackColor = Color.Transparent
            };

            _popup = new AutocompletePopup();
            _popup.Items.Add(_host);

            UiStyle.ThemeChanged += OnThemeChanged;
        }

        private void OnThemeChanged()
        {
            if (_disposed) return;
            _popup.BackColor = UiStyle.CardBackground;
            _popup.Invalidate(true);
            _content.Invalidate();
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

            _suggestions = suggestions;
            int width = showNoMatchHeader ? NoMatchWidth : NormalWidth;
            int itemHeight = showNoMatchHeader ? NoMatchItemHeight : NormalItemHeight;
            int paddingX = showNoMatchHeader ? NoMatchPaddingX : NormalPaddingX;
            int headerH = showNoMatchHeader ? HeaderHeight : 0;
            int listHeight = Math.Min(suggestions.Count, MaxVisibleItems) * itemHeight;
            int totalHeight = headerH + listHeight;

            // Start with no selection — user must press ↓ to enter navigation
            _selectedIndex = -1;
            _content.SetItems(suggestions, showNoMatchHeader, itemHeight, paddingX);
            _content.Size = new Size(width, totalHeight);
            _host.Size = new Size(width, totalHeight);
            _popup.Size = new Size(width, totalHeight);
            _popup.ApplyRegion();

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
            _suggestions = new List<AutocompleteSuggestion>();
            _selectedIndex = -1;
            _content.SetItems(_suggestions, false, NormalItemHeight, NormalPaddingX);
        }

        /// <summary>Move highlight down one row.</summary>
        public bool SelectNext()
        {
            if (!_popup.Visible) return false;
            int next = _selectedIndex + 1;
            if (next < _content.ItemCount)
            {
                SetSelectedIndex(next);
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
                SetSelectedIndex(prev);
            }
            return true;
        }

        private void SetSelectedIndex(int index)
        {
            _selectedIndex = index;
            _content.SelectedIndex = index;
        }

        private void OnSuggestionClicked(int index)
        {
            if (index < 0 || index >= _suggestions.Count) return;
            SetSelectedIndex(index);
            AcceptSelected();
        }

        /// <summary>Accept the currently highlighted item. Returns true if one was accepted.</summary>
        public bool AcceptSelected()
        {
            if (!_popup.Visible || _selectedIndex < 0 || _selectedIndex >= _suggestions.Count)
                return false;

            var suggestion = _suggestions[_selectedIndex];
            Hide();
            SuggestionSelected?.Invoke(suggestion);
            return true;
        }

        /// <summary>True when the dropdown is visible and an item is highlighted.</summary>
        public bool HasSelection => _popup.Visible && _selectedIndex >= 0;

        // ── Rendering ─────────────────────────────────────────────────────────────

        /// <summary>Non-activating popup window with the page-05 rounded card + border.</summary>
        private sealed class AutocompletePopup : ToolStripDropDown
        {
            public AutocompletePopup()
            {
                Padding = Padding.Empty;
                AutoSize = false;
                DropShadowEnabled = true;
                AutoClose = false;   // we manage visibility ourselves
                BackColor = UiStyle.CardBackground;
                Renderer = new PopupRenderer();
            }

            /// <summary>Clips the popup (and its content) to the rounded card shape.</summary>
            public void ApplyRegion()
            {
                var old = Region;
                Region = new Region(UiStyle.RoundedRectPath(
                    new Rectangle(0, 0, Width, Height), CornerRadius));
                old?.Dispose();
            }

            private sealed class PopupRenderer : ToolStripRenderer
            {
                protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
                {
                    var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                    using (var brush = new SolidBrush(UiStyle.CardBackground))
                    using (var path = UiStyle.RoundedRectPath(bounds, CornerRadius))
                    {
                        e.Graphics.FillPath(brush, path);
                    }

                    using (var pen = new Pen(UiStyle.Border, 1f))
                    using (var path = UiStyle.RoundedRectPath(bounds, CornerRadius))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }

                protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
                {
                    // Border is drawn with the rounded background above.
                }
            }
        }

        /// <summary>Owner-drawn header + single-line suggestion rows.</summary>
        private sealed class AutocompleteContent : Panel
        {
            private readonly Font _headerFont = AppFonts.Get(9.5f);
            private List<AutocompleteSuggestion> _items = new();
            private int _selectedIndex = -1;
            private bool _showHeader;
            private int _itemHeight = NormalItemHeight;
            private int _paddingX = NormalPaddingX;

            public event Action<int>? SuggestionClicked;

            public AutocompleteContent()
            {
                BackColor = Color.Transparent;
                Margin = Padding.Empty;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                         ControlStyles.DoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            }

            public int ItemCount => _items.Count;

            public int SelectedIndex
            {
                get => _selectedIndex;
                set
                {
                    int clamped = Math.Max(-1, Math.Min(_items.Count - 1, value));
                    if (clamped == _selectedIndex) return;
                    _selectedIndex = clamped;
                    Invalidate();
                }
            }

            public void SetItems(List<AutocompleteSuggestion> items, bool showHeader,
                int itemHeight, int paddingX)
            {
                _items = items;
                _showHeader = showHeader;
                _itemHeight = itemHeight;
                _paddingX = paddingX;
                _selectedIndex = -1;
                Invalidate();
            }

            private int FirstRowY => _showHeader ? HeaderHeight : 0;

            private int IndexFromPoint(Point p)
            {
                int y = p.Y - FirstRowY;
                if (y < 0) return -1;
                int index = y / _itemHeight;
                return index < _items.Count ? index : -1;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int index = IndexFromPoint(e.Location);
                if (index >= 0) SelectedIndex = index;
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                int index = IndexFromPoint(e.Location);
                if (index >= 0) SuggestionClicked?.Invoke(index);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;

                if (_showHeader)
                {
                    SmoothText.Draw(g, "No matching argument — try:", _headerFont,
                        UiStyle.TextSecondary,
                        new RectangleF(HeaderPaddingX, 1, Width - HeaderPaddingX * 2, HeaderHeight - 2));

                    using var divider = new Pen(UiStyle.Divider, 1f);
                    g.DrawLine(divider, 1, HeaderHeight - 1, Width - 2, HeaderHeight - 1);
                }

                int availW = Width - _paddingX * 2 - 2;
                for (int i = 0; i < _items.Count; i++)
                {
                    int rowY = FirstRowY + i * _itemHeight;
                    if (rowY >= Height - 1) break;

                    var suggestion = _items[i];
                    bool isSelected = i == _selectedIndex;

                    if (isSelected)
                    {
                        // Inset by 1px so the popup's rounded border stays visible.
                        int fillY = Math.Max(1, rowY);
                        int fillH = Math.Min(rowY + _itemHeight, Height - 1) - fillY;
                        using var bgBrush = new SolidBrush(UiStyle.HoverBackground);
                        g.FillRectangle(bgBrush, 1, fillY, Width - 2, Math.Max(0, fillH));
                    }

                    var mainFont = AppFonts.Body;
                    int mainW = (int)Math.Min(Math.Ceiling(SmoothText.Measure(g, suggestion.Text, mainFont)), availW);

                    SmoothText.Draw(g, suggestion.Text, mainFont,
                        isSelected ? UiStyle.HoverText : UiStyle.TextPrimary,
                        new RectangleF(_paddingX, rowY, mainW, _itemHeight));

                    if (!string.IsNullOrEmpty(suggestion.Description))
                    {
                        int descX = _paddingX + mainW + DescriptionGap;
                        int descW = Width - 1 - _paddingX - descX;
                        if (descW > 0)
                        {
                            SmoothText.Draw(g, $"- {suggestion.Description}", AppFonts.Caption,
                                UiStyle.TextSecondary,
                                new RectangleF(descX, rowY, descW, _itemHeight));
                        }
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _headerFont.Dispose();
                base.Dispose(disposing);
            }
        }

        // ── Disposal ──────────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UiStyle.ThemeChanged -= OnThemeChanged;
            _popup.Dispose();
            _content.Dispose();
        }
    }
}
