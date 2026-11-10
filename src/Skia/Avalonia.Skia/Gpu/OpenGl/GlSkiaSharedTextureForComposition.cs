using System;
using Avalonia.OpenGL;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia;

internal class GlSkiaSharedTextureForComposition : ICompositionImportableOpenGlSharedTexture,
    ICompositionOpenGlSharedTextureSynchronization
{
    private const ulong TimeoutIgnored = 0xFFFFFFFFFFFFFFFF;

    // Signaled when the GPU has completed the frame that was drawn last
    private IntPtr _drawFence;
    // Signaled when the GPU has completed the compositor's last read
    private IntPtr _readFence;

    public IGlContext Context { get; }
    private readonly object _lock = new();

    public GlSkiaSharedTextureForComposition(IGlContext context, int textureId, int internalFormat, PixelSize size)
    {
        Context = context;
        TextureId = textureId;
        InternalFormat = internalFormat;
        Size = size;
    }
    public void Dispose(IGlContext context)
    {
        lock (_lock)
        {
            if(TextureId == 0)
                return;
            try
            {
                using (context.EnsureCurrent())
                {
                    context.GlInterface.DeleteTexture(TextureId);
                    if (_drawFence != IntPtr.Zero)
                        context.GlInterface.DeleteSync(_drawFence);
                    if (_readFence != IntPtr.Zero)
                        context.GlInterface.DeleteSync(_readFence);
                    _drawFence = _readFence = IntPtr.Zero;
                }
            }
            catch
            {
                // Ignore
            }
            
            TextureId = 0;
        }
    }

    public int TextureId { get; private set; }
    public int InternalFormat { get; }
    public PixelSize Size { get; }
    public void Dispose()
    {
        Dispose(Context);
    }

    public void BeginDraw() => WaitFor(Context.GlInterface, ref _readFence);

    public void EndDraw() => Signal(Context.GlInterface, ref _drawFence);

    /// <summary>
    /// Makes the commands that follow in the compositor's context wait for the frame that was drawn last.
    /// </summary>
    public void BeginRead(GlInterface gl) => WaitFor(gl, ref _drawFence);

    /// <summary>
    /// Makes the next frame drawn into the texture wait for the commands issued so far in the compositor's
    /// context.
    /// </summary>
    public void EndRead(GlInterface gl) => Signal(gl, ref _readFence);

    // The wait is in the GL server: the calling thread does not block, the commands that follow in its context do
    private void WaitFor(GlInterface gl, ref IntPtr fence)
    {
        IntPtr sync;
        lock (_lock)
        {
            sync = fence;
            fence = IntPtr.Zero;
        }

        if (sync == IntPtr.Zero)
            return;
        gl.WaitSync(sync, 0, TimeoutIgnored);
        gl.DeleteSync(sync);
    }

    private void Signal(GlInterface gl, ref IntPtr fence)
    {
        if (!gl.IsFenceSyncAvailable || !gl.IsWaitSyncAvailable || !gl.IsDeleteSyncAvailable)
        {
            // No sync objects: wait here for the GPU
            gl.Finish();
            return;
        }

        var sync = gl.FenceSync(GL_SYNC_GPU_COMMANDS_COMPLETE, 0);
        // A fence that is not flushed may never be signaled for the other context
        gl.Flush();
        IntPtr old;
        lock (_lock)
        {
            old = fence;
            fence = sync;
        }

        if (old != IntPtr.Zero)
            gl.DeleteSync(old);
    }
}