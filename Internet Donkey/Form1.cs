using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Internet_Donkey
{
    public partial class AppWindow : Form
    {
        public AppWindow()
        {
            InitializeComponent();

            // Wire up address bar and tab events
            this.tabControl.SelectedIndexChanged += TabControl_SelectedIndexChanged;
            this.textBox1.KeyDown += TextBox1_KeyDown;
            this.textBox1.MouseClick += TextBox1_MouseClick;

            CreateNewTab();
        }

        private void AppWindow_Load(object sender, EventArgs e)
        {
        }

        private void CreateNewTab(string url = "homepage.html")
        {
            var tabPage = new TabPage("New tab");

            // Create WebView2
            var web = new Microsoft.Web.WebView2.WinForms.WebView2
            {
                Dock = DockStyle.Fill
            };

            tabPage.Controls.Add(web);
            tabControl.TabPages.Add(tabPage);
            tabControl.SelectedTab = tabPage;

            // Resolve initial URL (local fallback -> google) but don't convert search here
            string initialResolved = ResolveUrlOrFallback(url);

            web.CoreWebView2InitializationCompleted += (s, e) =>
            {
                if (!e.IsSuccess) return;

                // Update tab title and address bar when navigation completes
                web.CoreWebView2.NavigationCompleted += (sender, args) =>
                {
                    try
                    {
                        var title = web.CoreWebView2.DocumentTitle;
                        tabPage.Text = string.IsNullOrWhiteSpace(title) ? "New tab" : title;

                        // Update address bar with the current URI (prefer the control Source if available)
                        string current = web.Source != null ? web.Source.AbsoluteUri :
                                         (web.CoreWebView2 != null ? web.CoreWebView2.Source : null);
                        if (!string.IsNullOrEmpty(current) && tabControl.SelectedTab == tabPage)
                            UpdateAddressBarText(current);
                    }
                    catch { }
                };

                // Also update title on history change (keeps previous behavior)
                web.CoreWebView2.HistoryChanged += (sender, args) =>
                {
                    try
                    {
                        var title = web.CoreWebView2.DocumentTitle;
                        tabPage.Text = string.IsNullOrWhiteSpace(title) ? "New tab" : title;
                        if (tabControl.SelectedTab == tabPage)
                        {
                            string current = web.Source != null ? web.Source.AbsoluteUri :
                                             (web.CoreWebView2 != null ? web.CoreWebView2.Source : null);
                            if (!string.IsNullOrEmpty(current))
                                UpdateAddressBarText(current);
                        }
                    }
                    catch { }
                };

                // Navigate to resolved initial URL
                try
                {
                    web.CoreWebView2.Navigate(initialResolved);
                }
                catch { }
            };

            web.EnsureCoreWebView2Async();
        }

        /// <summary>
        /// KeyDown on address bar: Enter => navigate current tab.
        /// </summary>
        private void TextBox1_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                NavigateFromAddressBar(textBox1.Text.Trim());
            }
        }

        private void TextBox1_MouseClick(object sender, MouseEventArgs e)
        {
            // Select all on first click like many browsers
            if (!string.IsNullOrEmpty(textBox1.Text))
                textBox1.SelectAll();
        }

        /// <summary>
        /// Navigate current WebView2 using address bar input. Implements simple heuristics:
        /// - If input is an absolute URI -> navigate as-is
        /// - If input looks like a local file (exists relative to app) -> file:// URI
        /// - If input contains a dot -> assume http:// when scheme missing
        /// - Otherwise perform Google search
        /// </summary>
        private void NavigateFromAddressBar(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return;

            var web = GetCurrentWebView();
            if (web == null)
                return;

            string target = BuildNavigationUrl(input);

            // If CoreWebView2 is ready navigate immediately; otherwise ensure initialization then navigate.
            if (web.CoreWebView2 != null)
            {
                try { web.CoreWebView2.Navigate(target); }
                catch { }
            }
            else
            {
                web.CoreWebView2InitializationCompleted += (s, e) =>
                {
                    if (!e.IsSuccess) return;
                    try { web.CoreWebView2.Navigate(target); }
                    catch { }
                };
                // ensure initialization in case it wasn't started
                try { web.EnsureCoreWebView2Async(); } catch { }
            }
        }

        /// <summary>
        /// Build final URL from address-bar input.
        /// </summary>
        private string BuildNavigationUrl(string input)
        {
            // If it's already an absolute URI, return it
            if (Uri.TryCreate(input, UriKind.Absolute, out Uri parsed) && !string.IsNullOrEmpty(parsed.Scheme))
            {
                // If file URI, verify file exists
                if (parsed.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(parsed.LocalPath))
                        return parsed.AbsoluteUri;
                    // fallback to Google if not found
                    return "https://www.google.com";
                }

                return input;
            }

            // If looks like a local file relative to app folder
            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? Application.StartupPath;
            string candidate = Path.Combine(baseDir, input);
            if (File.Exists(candidate))
                return new Uri(candidate).AbsoluteUri;

            // If input contains spaces or no dot -> treat as search
            bool containsSpace = input.IndexOf(' ') >= 0;
            bool containsDot = input.IndexOf('.') >= 0;
            if (containsSpace || !containsDot)
            {
                return "https://www.google.com/search?q=" + Uri.EscapeDataString(input);
            }

            // Otherwise assume http if scheme missing
            return "http://" + input;
        }

        /// <summary>
        /// Existing ResolveUrlOrFallback kept for compatibility with other callers.
        /// </summary>
        private string ResolveUrlOrFallback(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return "https://www.google.com";

            if (Uri.TryCreate(url, UriKind.Absolute, out Uri parsed) && !string.IsNullOrEmpty(parsed.Scheme))
            {
                if (parsed.Scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
                {
                    string localPath = parsed.LocalPath;
                    if (File.Exists(localPath))
                        return parsed.AbsoluteUri;
                    else
                        return "https://www.google.com";
                }

                return url;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? Application.StartupPath;
            string candidatePath = Path.Combine(baseDir, url);

            if (File.Exists(candidatePath))
            {
                return new Uri(candidatePath).AbsoluteUri;
            }

            return "https://www.google.com";
        }

        private void button_Click(object sender, EventArgs e)
        {
            CreateNewTab();
        }

        private void button1_Click(object sender, EventArgs e)
        {
            CreateNewTab();
        }

        private WebView2 GetCurrentWebView()
        {
            if (tabControl.TabPages.Count == 0) return null;

            var tab = tabControl.SelectedTab;
            if (tab == null || tab.Controls.Count == 0) return null;

            return tab.Controls.OfType<WebView2>().FirstOrDefault();
        }

        private void button3_Click(object sender, EventArgs e)
        {
            var web = GetCurrentWebView();
            if (web != null && web.CanGoForward)
                web.GoForward();
        }

        private void button2_Click(object sender, EventArgs e)
        {
            var web = GetCurrentWebView();
            if (web != null && web.CanGoBack)
                web.GoBack();
        }

        // When the selected tab changes, update the address bar to the page URL of the selected tab
        private void TabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            var web = GetCurrentWebView();
            if (web == null)
            {
                UpdateAddressBarText(string.Empty);
                return;
            }

            // If web is initialized, prefer control Source; otherwise try CoreWebView2.Source
            string current = null;
            if (web.CoreWebView2 != null)
                current = web.CoreWebView2.Source;
            if (string.IsNullOrEmpty(current) && web.Source != null)
                current = web.Source.AbsoluteUri;

            UpdateAddressBarText(current ?? string.Empty);
        }

        private void UpdateAddressBarText(string text)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => textBox1.Text = text));
            }
            else
            {
                textBox1.Text = text;
            }
        }

        // Owner-draw tab header and tab close handlers remain unchanged from previous implementation
        private void tabControl_DrawItem(object sender, DrawItemEventArgs e)
        {
            var g = e.Graphics;
            var tab = tabControl.TabPages[e.Index];
            var tabRect = tabControl.GetTabRect(e.Index);

            if (e.State.HasFlag(DrawItemState.Selected))
                g.FillRectangle(SystemBrushes.ControlLightLight, tabRect);
            else
                g.FillRectangle(SystemBrushes.Control, tabRect);

            var textRect = new Rectangle(tabRect.Left + 6, tabRect.Top + 2, tabRect.Width - 22, tabRect.Height - 4);
            TextRenderer.DrawText(g, tab.Text, tabControl.Font, textRect, tabControl.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            var closeRect = new Rectangle(tabRect.Right - 18, tabRect.Top + 4, 14, 14);
            using (var pen = new Pen(Color.Gray))
            {
                g.DrawRectangle(pen, closeRect);
            }
            TextRenderer.DrawText(g, "x", tabControl.Font, closeRect, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void tabControl_MouseDown(object sender, MouseEventArgs e)
        {
            for (int i = 0; i < tabControl.TabPages.Count; i++)
            {
                var r = tabControl.GetTabRect(i);
                var closeRect = new Rectangle(r.Right - 18, r.Top + 4, 14, 14);
                if (closeRect.Contains(e.Location))
                {
                    var tabPage = tabControl.TabPages[i];

                    var webInTab = tabPage.Controls.OfType<WebView2>().FirstOrDefault();
                    if (webInTab != null)
                    {
                        try { webInTab.Dispose(); } catch { }
                    }

                    tabControl.TabPages.Remove(tabPage);
                    tabPage.Dispose();
                    break;
                }
            }
        }
    }
}