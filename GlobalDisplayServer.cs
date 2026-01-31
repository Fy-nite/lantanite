using StarChart.stdlib.W11;

namespace Lantanite
{
    /// <summary>
    /// Global singleton to access the display server from external apps.
    /// This should be set by the StarChart runtime when launching the app.
    /// </summary>
    public static class GlobalDisplayServer
    {
        public static DisplayServer? Instance { get; set; }
    }
}

namespace StarChart.stdlib.W11
{
    /// <summary>
    /// Extension to the W11 namespace for global display server access.
    /// </summary>
    public static class GlobalDisplayServer
    {
        public static DisplayServer? Instance { get; set; }
    }
}
