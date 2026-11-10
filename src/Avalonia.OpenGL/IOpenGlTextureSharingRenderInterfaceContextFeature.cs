using System.Collections.Generic;
using Avalonia.Rendering.Composition;

namespace Avalonia.OpenGL
{
    public interface IOpenGlTextureSharingRenderInterfaceContextFeature
    {
        bool CanCreateSharedContext { get; }
        IGlContext? CreateSharedContext(IEnumerable<GlVersion>? preferredVersions = null);
        ICompositionImportableOpenGlSharedTexture CreateSharedTextureForComposition(IGlContext context, PixelSize size);
    }

    public interface ICompositionImportableOpenGlSharedTexture : ICompositionImportableSharedGpuContextImage
    {
        int TextureId { get; }
        int InternalFormat { get; }
        PixelSize Size { get; }
    }

    /// <summary>
    /// Orders the commands of the context that draws into a shared texture against the commands of the
    /// compositor's context, which reads it. A flush does not order the commands of two contexts: without this,
    /// the compositor can read a frame that is not drawn yet, and the next frame can overwrite a texture that
    /// the compositor has not read yet.
    /// An <see cref="ICompositionImportableOpenGlSharedTexture"/> can implement this interface.
    /// </summary>
    public interface ICompositionOpenGlSharedTextureSynchronization
    {
        /// <summary>
        /// Makes the commands that follow in the drawing context wait for the compositor's last read of the
        /// texture. Called with the drawing context current, before a frame is drawn into the texture.
        /// </summary>
        void BeginDraw();

        /// <summary>
        /// Makes the compositor's next read of the texture wait for the commands issued so far in the drawing
        /// context. Called with the drawing context current, after a frame is drawn and before it is presented.
        /// </summary>
        void EndDraw();
    }
}
