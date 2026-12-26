using System.Drawing;
using System.Windows.Forms;

internal sealed class Tray : IDisposable
{
    readonly Icon icon;
    readonly ContextMenuStrip menu = new();
    readonly NotifyIcon notification;
    internal ToolStripItem Open { get; }
    internal ToolStripItem Quit { get; }
    internal bool Visible => notification.Visible;

    internal Tray(Action reveal, Action quit, bool preview)
    {
        icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (Icon)SystemIcons.Application.Clone();
        Open = menu.Items.Add("Open FocusOS", null, (_, _) => reveal());
        menu.Items.Add(new ToolStripSeparator());
        Quit = menu.Items.Add("Quit FocusOS", null, (_, _) => quit());
        notification = new NotifyIcon
        {
            Icon = icon,
            Text = preview ? "FocusOS - Preview" : "FocusOS",
            ContextMenuStrip = menu,
            Visible = true
        };
        notification.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) reveal(); };
    }

    public void Dispose()
    {
        notification.Visible = false;
        notification.Dispose();
        menu.Dispose();
        icon.Dispose();
    }
}
