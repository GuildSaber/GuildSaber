using UnityEngine;

namespace GuildSaber.Mod.Helpers;

// TODO: Turn this garbage into shader
internal static class TextureUtils
{
    public struct FixedHeight
    {
        public int NewHeight;
        public int Position;
        public int TextureOffset;
    }

    public static Texture2D CropToHeight(Texture2D origin, Rect rect)
    {
        if (rect.y >= origin.height)
            return origin;

        var pixels = origin.GetPixels(0, (int)(origin.width - rect.y) / 2, origin.width, (int)rect.height);
        var result = new Texture2D(origin.width, (int)rect.height);

        result.SetPixels(pixels);
        result.Apply();

        return result;
    }

    public static FixedHeight GetHeight(int imageViewWidth, int imageViewHeight, int textureWidth, int textureHeight)
    {
        if (imageViewHeight > textureHeight)
        {
            var nonModified = new FixedHeight
            {
                NewHeight = textureHeight,
                TextureOffset = 0
            };

            return nonModified;
        }

        var wantedImageSize = (int)(textureWidth * ((float)imageViewHeight / imageViewWidth));
        return new FixedHeight
        {
            NewHeight = wantedImageSize,
            TextureOffset = textureHeight / 2 - wantedImageSize / 2
        };
    }
}