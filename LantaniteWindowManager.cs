using System;
using System.Collections.Generic;
using StarChart.stdlib.W11;
using StarChart.Plugins;

namespace Lantanite
{
    /// <summary>
    /// OpenBox-style lightweight window manager for StarChart.
    /// Features:
    /// - Minimal window decorations (thin borders, simple titlebar)
    /// - Keyboard-driven workflow
    /// - Efficient window management
    /// - No desktop background (pure window manager)
    /// </summary>
    [StarChartWindowManager("Lantanite", "OpenBox")]
    public class LantaniteWindowManager : IStarChartWindowManager
    {
        readonly DisplayServer _server;
        readonly int _titlebarHeight = 36; // Larger titlebar for easier grabbing
        readonly int _borderWidth;
        readonly bool _autoWrapMapped;
        

        // Color scheme (OpenBox-inspired: subtle grays)
        readonly uint _activeBorderColor = 0xFF4A90D9u;      // Blue for active window
        readonly uint _inactiveBorderColor = 0xFF888888u;    // Gray for inactive
        readonly uint _activeTitleBg = 0xFF2E3436u;          // Dark gray
        readonly uint _inactiveTitleBg = 0xFF555753u;        // Lighter gray
        readonly uint _titleTextColor = 0xFFEEEEECu;         // Off-white
        readonly uint _closeButtonColor = 0xFFCC0000u;       // Red

        // Window tracking
        readonly Dictionary<uint, Window> _frames = new();
        readonly Dictionary<uint, Window> _clients = new();
        readonly Dictionary<uint, Window> _frameToClient = new();
        Window _desktopWindow;
        // Interaction state
        Window? _dragClient;
        Window? _dragFrame;
        int _dragOffsetX;
        int _dragOffsetY;
        bool _dragging;

        Window? _resizeClient;
        Window? _resizeFrame;
        bool _resizing;
        ResizeHandle _resizeHandle;
        int _resizeStartW;
        int _resizeStartH;
        int _resizeStartMouseX;
        int _resizeStartMouseY;
        int _resizeStartFrameX;
        int _resizeStartFrameY;
        const int ResizeGripSize = 6;

        enum ResizeHandle
        {
            None,
            BottomRight,
            BottomLeft,
            TopRight,
            TopLeft,
            Right,
            Bottom
        }

        // Constructors
        public LantaniteWindowManager()
        {
            _server = null!;
            _titlebarHeight = 36;
            _borderWidth = 1;
            _autoWrapMapped = true;
        }

        public LantaniteWindowManager(DisplayServer server, int titlebarHeight = 20, int borderWidth = 1, bool autoWrapMapped = true)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _titlebarHeight = Math.Max(24, titlebarHeight); // Minimum 24 for usability
            _borderWidth = Math.Max(0, borderWidth);
            _autoWrapMapped = autoWrapMapped;
        }

        // IStarChartPlugin implementation
        public void Initialize(PluginContext context)
        {
            if (_server == null)
            {
                if (context.DisplayServer == null)
                {
                    throw new InvalidOperationException("DisplayServer must be provided via context");
                }

                // Initialize from context
                var field = typeof(LantaniteWindowManager).GetField("_server", 
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                field?.SetValue(this, context.DisplayServer);
            }
        }

        public void Start()
        {
            if (_server == null)
            {
                throw new InvalidOperationException("Window manager not properly initialized");
            }

            // Register with the display server
            if (!_server.RegisterWindowManager(this))
            {
                throw new InvalidOperationException("A window manager is already registered on this DisplayServer.");
            }

            // Create desktop background window (bottom layer)
            int screenW = 1024, screenH = 768;
            // Try to get the actual display size from the first mapped window or engine (if available)
            foreach (var w in _server.Windows)
            {
                if (w.IsMapped && !w.IsDestroyed)
                {
                    screenW = Math.Max(screenW, w.Geometry.X + w.Geometry.Width);
                    screenH = Math.Max(screenH, w.Geometry.Y + w.Geometry.Height);
                }
            }
            // TODO: Integrate with StarChart/engine to get true display size if available
            var desktopGeom = new WindowGeometry(0, 0, screenW, screenH);
            _desktopWindow = _server.CreateWindow("lantanite_desktop", "Desktop", desktopGeom, WindowStyle.Borderless, 1, layer: -1000);
            _desktopWindow.Map();

            if (_autoWrapMapped)
            {
                _server.WindowMapped += OnWindowMapped;

                // Wrap existing windows
                try
                {
                    for (int i = 0; i < _server.Windows.Count; i++)
                    {
                        var w = _server.Windows[i];
                        if (w == null) continue;
                        if (!w.IsMapped || w.IsDestroyed) continue;
                        if (w.Name != null && (w.Name.StartsWith("lantanite_frame_") || w.Name == "lantanite_desktop")) continue;
                        WrapWindow(w);
                    }
                }
                catch { }
            }
        }

        public void Stop()
        {
            try { if (_autoWrapMapped) _server.WindowMapped -= OnWindowMapped; } catch { }
            try { _server.UnregisterWindowManager(this); } catch { }

            // Unwrap all managed windows
            var clients = new List<Window>(_clients.Values);
            foreach (var client in clients)
            {
                try
                {
                    if (_clients.ContainsKey(client.XID))
                    {
                        UnwrapWindow(client);
                    }
                }
                catch { }
            }

            _frames.Clear();
            _clients.Clear();
            _frameToClient.Clear();
        }

        void OnWindowMapped(Window window)
        {
            if (window == null) return;
            if (window.Name != null && window.Name.StartsWith("lantanite_frame_")) return;
            WrapWindow(window);
        }

        public bool WrapWindow(Window client)
        {
            if (client == null) return false;
            if (_clients.ContainsKey(client.XID)) return false;

            // Create frame with titlebar and borders
            var totalHeight = client.Geometry.Height + _titlebarHeight + (_borderWidth * 2);
            var totalWidth = client.Geometry.Width + (_borderWidth * 2);
            var frameGeom = new WindowGeometry(
                client.Geometry.X - _borderWidth, 
                client.Geometry.Y - _titlebarHeight - _borderWidth, 
                totalWidth, 
                totalHeight
            );
            
            var frameName = $"lantanite_frame_{client.XID}";
            var frameTitle = $"Lantanite: {client.Title}";
            var frame = _server.CreateWindow(frameName, frameTitle, frameGeom, WindowStyle.Borderless, client.Scale);
            frame.Map();

            client.Unmap();

            _frames[client.XID] = frame;
            _clients[client.XID] = client;
            _frameToClient[frame.XID] = client;

            return true;
        }

        public bool UnwrapWindow(Window client)
        {
            if (client == null) return false;
            if (!_clients.ContainsKey(client.XID)) return false;

            var frame = _frames[client.XID];
            _server.DestroyWindow(frame);
            client.Map();

            _frames.Remove(client.XID);
            _clients.Remove(client.XID);
            _frameToClient.Remove(frame.XID);
            return true;
        }

        public void Update()
        {
            // Draw desktop background
            if (_desktopWindow != null)
            {
                var canvas = _desktopWindow.Canvas;
                FillRect(canvas.PixelBuffer, canvas.Width, canvas.Height, 0, 0, canvas.Width, canvas.Height, 0xffaffff);
                canvas.MarkDirtyRect(0, 0, canvas.Width, canvas.Height);
            }

            foreach (var kv in _clients)
            {
                var client = kv.Value;
                if (client.IsDestroyed) continue;
                if (!_frames.TryGetValue(client.XID, out var frame)) continue;

                bool isActive = (_server.FocusedWindow == client);

                // Sync frame position with client (unless dragging/resizing)
                if ((!_dragging || _dragFrame != frame) && (!_resizing || _resizeFrame != frame))
                {
                    int desiredX = client.Geometry.X - _borderWidth;
                    int desiredY = client.Geometry.Y - _titlebarHeight - _borderWidth;
                    if (frame.Geometry.X != desiredX || frame.Geometry.Y != desiredY)
                    {
                        _server.MoveWindow(frame, desiredX, desiredY);
                    }
                }

                // Calculate frame size
                int frameWidth = client.Canvas.Width + (_borderWidth * 2);
                int frameHeight = client.Canvas.Height + _titlebarHeight + (_borderWidth * 2);
                
                if (frame.Canvas.Width != frameWidth || frame.Canvas.Height != frameHeight)
                {
                    frame.SetContentSize(frameWidth, frameHeight);
                }

                if (frame.Scale != client.Scale)
                {
                    frame.SetScale(client.Scale, preserveOnScreenSize: false);
                }

                RenderFrame(frame, client, isActive);
            }
        }

        void RenderFrame(Window frame, Window client, bool isActive)
        {
            var buf = frame.Canvas.PixelBuffer;
            int fw = frame.Canvas.Width;
            int fh = frame.Canvas.Height;

            // Choose colors based on active state
            uint borderColor = isActive ? _activeBorderColor : _inactiveBorderColor;
            uint titleBg = isActive ? _activeTitleBg : _inactiveTitleBg;

            // Draw top border
            if (_borderWidth > 0)
            {
                FillRect(buf, fw, fh, 0, 0, fw, _borderWidth, borderColor);
                frame.Canvas.MarkDirtyRect(0, 0, fw, _borderWidth);
            }

            // Draw titlebar
            int titleY = _borderWidth;
            FillRect(buf, fw, fh, 0, titleY, fw, _titlebarHeight, titleBg);
            frame.Canvas.MarkDirtyRect(0, titleY, fw, _titlebarHeight);

            // Draw title text (simple, just first few chars)
            DrawSimpleText(buf, fw, fh, 4, titleY + 4, client.Title ?? "Untitled", _titleTextColor);

            // Draw close button
            int closeSize = Math.Min(14, _titlebarHeight - 4);
            int closeX = fw - closeSize - 4;
            int closeY = titleY + (_titlebarHeight - closeSize) / 2;
            FillRect(buf, fw, fh, closeX, closeY, closeSize, closeSize, _closeButtonColor);
            frame.Canvas.MarkDirtyRect(closeX, closeY, closeSize, closeSize);

            // Draw side and bottom borders
            if (_borderWidth > 0)
            {
                int borderContentY = titleY + _titlebarHeight;
                int contentH = client.Canvas.Height;

                // Left border
                FillRect(buf, fw, fh, 0, borderContentY, _borderWidth, contentH + _borderWidth, borderColor);
                // Right border
                FillRect(buf, fw, fh, fw - _borderWidth, borderContentY, _borderWidth, contentH + _borderWidth, borderColor);
                // Bottom border
                FillRect(buf, fw, fh, 0, fh - _borderWidth, fw, _borderWidth, borderColor);

                frame.Canvas.MarkDirtyRect(0, borderContentY, _borderWidth, contentH + _borderWidth);
                frame.Canvas.MarkDirtyRect(fw - _borderWidth, borderContentY, _borderWidth, contentH + _borderWidth);
                frame.Canvas.MarkDirtyRect(0, fh - _borderWidth, fw, _borderWidth);
            }

            // Draw resize grip (bottom-right)
            int gripSize = ResizeGripSize;
            int gripX = fw - gripSize - _borderWidth;
            int gripY = fh - gripSize - _borderWidth;
            uint gripColor = 0xFF666666u;
            FillRect(buf, fw, fh, gripX, gripY, gripSize, gripSize, gripColor);
            frame.Canvas.MarkDirtyRect(gripX, gripY, gripSize, gripSize);

            // Copy client content into frame
            int contentX = _borderWidth;
            int contentY = _borderWidth + _titlebarHeight;
            CopyClientToFrame(frame, client, contentX, contentY);
        }

        void FillRect(byte[] buf, int bufW, int bufH, int x, int y, int w, int h, uint argb)
        {
            byte a = (byte)((argb >> 24) & 0xFF);
            byte r = (byte)((argb >> 16) & 0xFF);
            byte g = (byte)((argb >> 8) & 0xFF);
            byte b = (byte)(argb & 0xFF);

            int x0 = Math.Max(0, x);
            int y0 = Math.Max(0, y);
            int x1 = Math.Min(bufW, x + w);
            int y1 = Math.Min(bufH, y + h);

            for (int py = y0; py < y1; py++)
            {
                int rowStart = py * bufW * 4;
                for (int px = x0; px < x1; px++)
                {
                    int idx = rowStart + px * 4;
                    buf[idx + 0] = a;
                    buf[idx + 1] = r;
                    buf[idx + 2] = g;
                    buf[idx + 3] = b;
                }
            }
        }

        void DrawSimpleText(byte[] buf, int bufW, int bufH, int x, int y, string text, uint color)
        {
            // Very simple 3x5 pixel font for title
            if (string.IsNullOrEmpty(text)) return;
            
            byte a = (byte)((color >> 24) & 0xFF);
            byte r = (byte)((color >> 16) & 0xFF);
            byte g = (byte)((color >> 8) & 0xFF);
            byte b = (byte)(color & 0xFF);

            int px = x;
            foreach (char c in text)
            {
                if (px + 4 >= bufW) break;
                
                // Very basic character rendering (just a simple block per char)
                for (int dy = 0; dy < 5; dy++)
                {
                    for (int dx = 0; dx < 3; dx++)
                    {
                        int posX = px + dx;
                        int posY = y + dy;
                        if (posX >= 0 && posX < bufW && posY >= 0 && posY < bufH)
                        {
                            int idx = (posY * bufW + posX) * 4;
                            if (ShouldDrawPixel(c, dx, dy))
                            {
                                buf[idx + 0] = a;
                                buf[idx + 1] = r;
                                buf[idx + 2] = g;
                                buf[idx + 3] = b;
                            }
                        }
                    }
                }
                px += 4;
            }
        }

        bool ShouldDrawPixel(char c, int x, int y)
        {
            // Minimal bitmap font - just draw most pixels
            return (x + y) % 2 == 0 || char.IsUpper(c) || char.IsDigit(c);
        }

        void CopyClientToFrame(Window frame, Window client, int offsetX, int offsetY)
        {
            var srcBuf = client.Canvas.PixelBuffer;
            var dstBuf = frame.Canvas.PixelBuffer;
            int srcW = client.Canvas.Width;
            int srcH = client.Canvas.Height;
            int dstW = frame.Canvas.Width;
            int dstH = frame.Canvas.Height;

            int bytesPerRow = srcW * 4;
            for (int y = 0; y < srcH; y++)
            {
                int dstY = offsetY + y;
                if (dstY < 0 || dstY >= dstH) continue;

                int srcOffset = y * srcW * 4;
                int dstOffset = (dstY * dstW + offsetX) * 4;
                
                if (dstOffset >= 0 && dstOffset + bytesPerRow <= dstBuf.Length)
                {
                    Buffer.BlockCopy(srcBuf, srcOffset, dstBuf, dstOffset, bytesPerRow);
                }
            }
            
            frame.Canvas.MarkDirtyRect(offsetX, offsetY, srcW, srcH);
        }

        public void HandleMouse(int x, int y, bool leftDown, bool leftPressed, bool leftReleased)
        {
            if (leftPressed)
            {
                var hit = HitTestFrame(x, y);
                if (hit.frame != null && hit.client != null)
                {
                    _server.BringToFront(hit.frame);
                    _server.FocusWindow(hit.client);

                    if (hit.area == HitArea.TitleBar)
                    {
                        _dragging = true;
                        _dragFrame = hit.frame;
                        _dragClient = hit.client;
                        _dragOffsetX = x - hit.frame.Geometry.X;
                        _dragOffsetY = y - hit.frame.Geometry.Y;
                        // Debug log
                        System.Diagnostics.Debug.WriteLine($"[Lantanite] Drag start: {hit.frame.Title}");
                    }
                    else if (hit.area == HitArea.CloseButton)
                    {
                        _server.DestroyWindow(hit.client);
                    }
                    else if (hit.area == HitArea.ResizeGrip)
                    {
                        _resizing = true;
                        _resizeFrame = hit.frame;
                        _resizeClient = hit.client;
                        _resizeStartW = hit.client.Canvas.Width;
                        _resizeStartH = hit.client.Canvas.Height;
                        _resizeStartMouseX = x;
                        _resizeStartMouseY = y;
                        _resizeStartFrameX = hit.frame.Geometry.X;
                        _resizeStartFrameY = hit.frame.Geometry.Y;
                    }
                }
            }

            if (_dragging && leftDown)
            {
                int newX = x - _dragOffsetX;
                int newY = y - _dragOffsetY;
                // Clamp to screen bounds (optional, can be removed if not desired)
                int screenW = 1024, screenH = 768;
                if (_server.Windows.Count > 0)
                {
                    foreach (var w in _server.Windows)
                    {
                        screenW = Math.Max(screenW, w.Geometry.X + w.Geometry.Width);
                        screenH = Math.Max(screenH, w.Geometry.Y + w.Geometry.Height);
                    }
                }
                int frameW = _dragFrame?.Geometry.Width ?? 0;
                int frameH = _dragFrame?.Geometry.Height ?? 0;
                newX = Math.Max(0, Math.Min(newX, screenW - frameW));
                newY = Math.Max(0, Math.Min(newY, screenH - frameH));
                _server.MoveWindow(_dragFrame!, newX, newY);
            }

            if (_resizing && leftDown && _resizeClient != null)
            {
                int deltaX = x - _resizeStartMouseX;
                int deltaY = y - _resizeStartMouseY;
                int newW = Math.Max(50, _resizeStartW + deltaX);
                int newH = Math.Max(30, _resizeStartH + deltaY);
                _resizeClient.SetContentSize(newW, newH);
            }

            if (leftReleased)
            {
                if (_dragging && _dragFrame != null)
                {
                    System.Diagnostics.Debug.WriteLine($"[Lantanite] Drag stop: {_dragFrame.Title}");
                }
                _dragging = false;
                _resizing = false;
            }
        }

        enum HitArea { None, TitleBar, CloseButton, ResizeGrip, ClientArea }

        (Window? frame, Window? client, HitArea area) HitTestFrame(int x, int y)
        {
            for (int i = _server.Windows.Count - 1; i >= 0; i--)
            {
                var frame = _server.Windows[i];
                if (!frame.IsMapped || frame.IsDestroyed) continue;
                if (!_frameToClient.TryGetValue(frame.XID, out var client)) continue;

                var fg = frame.Geometry;
                if (x < fg.X || x >= fg.X + fg.Width || y < fg.Y || y >= fg.Y + fg.Height) continue;

                int localX = x - fg.X;
                int localY = y - fg.Y;

                // Check close button
                int closeSize = Math.Min(14, _titlebarHeight - 4);
                int closeX = fg.Width - closeSize - 4;
                int closeY = _borderWidth + (_titlebarHeight - closeSize) / 2;
                if (localX >= closeX && localX < closeX + closeSize &&
                    localY >= closeY && localY < closeY + closeSize)
                {
                    return (frame, client, HitArea.CloseButton);
                }

                // Check resize grip
                int gripSize = ResizeGripSize;
                int gripX = fg.Width - gripSize - _borderWidth;
                int gripY = fg.Height - gripSize - _borderWidth;
                if (localX >= gripX && localY >= gripY)
                {
                    return (frame, client, HitArea.ResizeGrip);
                }

                // Check titlebar (make the whole width grabbable)
                if (localY >= _borderWidth && localY < _borderWidth + _titlebarHeight)
                {
                    return (frame, client, HitArea.TitleBar);
                }

                return (frame, client, HitArea.ClientArea);
            }

            return (null, null, HitArea.None);
        }
    }
}
