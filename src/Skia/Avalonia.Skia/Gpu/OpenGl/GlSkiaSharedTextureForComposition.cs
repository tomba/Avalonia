using System;
using Avalonia.OpenGL;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia;

// A texture that two contexts of one share group use: the context of the control draws into it on the UI thread,
// and the context of the compositor reads it on the render thread. The object is the one thing that both sides
// hold, so the two fences live here.
//
// The order of the calls for one frame:
//
//   UI thread, control's context          render thread, compositor's context
//   BeginDraw()  waits for _readFence
//   (the control draws)
//   EndDraw()    sets _drawFence
//                                         BeginRead()  waits for _drawFence
//                                         (the copy)
//                                         EndRead()    sets _readFence
//
// A sync object is valid in every context of the share group, so a fence made in one context can be waited on
// and deleted in the other.
internal class GlSkiaSharedTextureForComposition : ICompositionImportableOpenGlSharedTexture,
    ICompositionOpenGlSharedTextureSynchronization
{
    // GL_TIMEOUT_IGNORED, the only timeout that glWaitSync() accepts
    private const ulong TimeoutIgnored = 0xFFFFFFFFFFFFFFFF;

    // The fences are GLsync handles, zero for none. Each is set by one side and taken by the other, on two
    // threads, under _lock.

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
                    // A fence that the other side never waited for, e.g. of the last frame before the control
                    // went away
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

    // ICompositionOpenGlSharedTextureSynchronization, called by SharedCompositionGlTexture with the control's
    // context, Context, current
    public void BeginDraw() => WaitFor(Context.GlInterface, ref _readFence);

    public void EndDraw() => Signal(Context.GlInterface, ref _drawFence);

    // The compositor's side, called by GlSkiaImportedImage.TakeSnapshot() with the compositor's context current.
    // gl is the interface of that context, not of Context.

    /// <summary>
    /// Makes the commands that follow in the compositor's context wait for the frame that was drawn last.
    /// </summary>
    public void BeginRead(GlInterface gl) => WaitFor(gl, ref _drawFence);

    /// <summary>
    /// Makes the next frame drawn into the texture wait for the commands issued so far in the compositor's
    /// context.
    /// </summary>
    public void EndRead(GlInterface gl) => Signal(gl, ref _readFence);

    // Makes the commands that follow in the current context wait for the fence that the other side has set, if
    // any. The wait is in the GL server: the calling thread does not block, the commands that follow in its
    // context do.
    private void WaitFor(GlInterface gl, ref IntPtr fence)
    {
        // The fence is taken, so that it is waited for and deleted once
        IntPtr sync;
        lock (_lock)
        {
            sync = fence;
            fence = IntPtr.Zero;
        }

        // No fence: the first frame of the texture, or a side without sync objects, which has called glFinish()
        // in Signal() and so has nothing left to wait for
        if (sync == IntPtr.Zero)
            return;
        gl.WaitSync(sync, 0, TimeoutIgnored);
        // GL keeps the object until the wait is over
        gl.DeleteSync(sync);
    }

    // Sets the fence of this side after the commands issued so far in the current context: the frame of the
    // control, or the copy of the compositor.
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
        // The fence is published after the flush, so the other side never waits on an unflushed one. A fence that
        // the other side did not take is replaced: only the latest frame, or the latest copy, matters.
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