using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Texture atlas system for efficiently packing multiple UI sprites/icons
/// into a single texture. Reduces draw calls and texture binds.
/// </summary>
public class TextureAtlas : IDisposable
{
    private readonly GL _gl;
    private uint _textureId;
    
    public int Width { get; private set; }
    public int Height { get; private set; }
    
    /// <summary>
    /// Sprite UV lookup: name → (UV min, UV max) in normalized [0,1] coordinates.
    /// </summary>
    private readonly Dictionary<string, AtlasEntry> _entries = new();
    
    // Packing state
    private int _currentX;
    private int _currentY;
    private int _rowHeight;
    private byte[] _pixelData;
    private bool _dirty;
    
    public TextureAtlas(GL gl, int width = 2048, int height = 2048)
    {
        _gl = gl;
        Width = width;
        Height = height;
        _pixelData = new byte[width * height * 4]; // RGBA
        _currentX = 0;
        _currentY = 0;
        _rowHeight = 0;
    }
    
    /// <summary>
    /// Initialize the GL texture.
    /// </summary>
    public unsafe void Initialize()
    {
        _textureId = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _textureId);
        
        fixed (byte* ptr = _pixelData)
        {
            _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba,
                (uint)Width, (uint)Height, 0,
                PixelFormat.Rgba, PixelType.UnsignedByte, ptr);
        }
        
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        
        Console.WriteLine($"[TextureAtlas] Initialized {Width}x{Height} atlas");
    }
    
    /// <summary>
    /// Add a sprite to the atlas. Uses simple row-based packing.
    /// </summary>
    /// <param name="name">Sprite name for lookup</param>
    /// <param name="pixels">RGBA pixel data</param>
    /// <param name="spriteWidth">Sprite width in pixels</param>
    /// <param name="spriteHeight">Sprite height in pixels</param>
    /// <returns>True if sprite fit in atlas</returns>
    public bool AddSprite(string name, byte[] pixels, int spriteWidth, int spriteHeight)
    {
        if (_entries.ContainsKey(name)) return true; // Already added
        
        // Check if sprite fits in current row
        if (_currentX + spriteWidth > Width)
        {
            // Move to next row
            _currentX = 0;
            _currentY += _rowHeight + 1; // 1px padding
            _rowHeight = 0;
        }
        
        // Check if sprite fits vertically
        if (_currentY + spriteHeight > Height)
        {
            Console.WriteLine($"[TextureAtlas] ⚠️ Atlas full! Cannot add '{name}' ({spriteWidth}x{spriteHeight})");
            return false;
        }
        
        // Copy pixel data into atlas
        for (int y = 0; y < spriteHeight; y++)
        {
            int srcOffset = y * spriteWidth * 4;
            int dstOffset = ((_currentY + y) * Width + _currentX) * 4;
            Array.Copy(pixels, srcOffset, _pixelData, dstOffset, spriteWidth * 4);
        }
        
        // Store UV coordinates
        var entry = new AtlasEntry
        {
            Name = name,
            PixelX = _currentX,
            PixelY = _currentY,
            PixelWidth = spriteWidth,
            PixelHeight = spriteHeight,
            UVMin = new Vector2((float)_currentX / Width, (float)_currentY / Height),
            UVMax = new Vector2((float)(_currentX + spriteWidth) / Width, 
                               (float)(_currentY + spriteHeight) / Height)
        };
        _entries[name] = entry;
        
        // Advance cursor
        _currentX += spriteWidth + 1; // 1px padding
        _rowHeight = Math.Max(_rowHeight, spriteHeight);
        _dirty = true;
        
        return true;
    }
    
    /// <summary>
    /// Upload any pending changes to the GPU.
    /// </summary>
    public unsafe void Upload()
    {
        if (!_dirty) return;
        
        _gl.BindTexture(TextureTarget.Texture2D, _textureId);
        fixed (byte* ptr = _pixelData)
        {
            _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0,
                (uint)Width, (uint)Height,
                PixelFormat.Rgba, PixelType.UnsignedByte, ptr);
        }
        _dirty = false;
    }
    
    /// <summary>
    /// Get UV coordinates for a named sprite.
    /// </summary>
    public bool TryGetUV(string name, out Vector2 uvMin, out Vector2 uvMax)
    {
        if (_entries.TryGetValue(name, out var entry))
        {
            uvMin = entry.UVMin;
            uvMax = entry.UVMax;
            return true;
        }
        uvMin = Vector2.Zero;
        uvMax = Vector2.One;
        return false;
    }
    
    /// <summary>
    /// Get all registered sprite entries.
    /// </summary>
    public IReadOnlyDictionary<string, AtlasEntry> Entries => _entries;
    
    /// <summary>
    /// Bind the atlas texture for rendering.
    /// </summary>
    public void Bind(uint textureUnit = 0)
    {
        _gl.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + textureUnit));
        _gl.BindTexture(TextureTarget.Texture2D, _textureId);
    }
    
    public uint GetTextureId() => _textureId;
    
    public void Dispose()
    {
        if (_textureId != 0)
        {
            _gl.DeleteTexture(_textureId);
            _textureId = 0;
        }
    }
}

/// <summary>
/// Entry in the texture atlas representing a single sprite/icon.
/// </summary>
public struct AtlasEntry
{
    public string Name;
    public int PixelX, PixelY;
    public int PixelWidth, PixelHeight;
    public Vector2 UVMin;  // Top-left UV in normalized [0,1]
    public Vector2 UVMax;  // Bottom-right UV in normalized [0,1]
}
