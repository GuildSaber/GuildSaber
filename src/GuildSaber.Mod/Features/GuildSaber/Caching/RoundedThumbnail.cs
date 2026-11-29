extern alias ImageSharp;
using System;
using System.IO;
using ImageSharp::SixLabors.ImageSharp;
using ImageSharp::SixLabors.ImageSharp.Formats.Gif;
using ImageSharp::SixLabors.ImageSharp.Formats.Jpeg;
using ImageSharp::SixLabors.ImageSharp.Formats.Png;
using ImageSharp::SixLabors.ImageSharp.Memory;
using ImageSharp::SixLabors.ImageSharp.Metadata;
using ImageSharp::SixLabors.ImageSharp.PixelFormats;
using ImageSharp::SixLabors.ImageSharp.Processing;

namespace GuildSaber.Mod.Features.GuildSaber.Caching;

internal sealed record RoundedThumbnail(int Width, int Height, Rgba32[] Pixels)
{
    private const int MaxSize = 256;
    private static readonly Configuration _configuration = CreateConfiguration();

    private static Configuration CreateConfiguration()
    {
        var configuration = new Configuration(new GifConfigurationModule(), new JpegConfigurationModule(),
            new PngConfigurationModule())
        {
            MaxDegreeOfParallelism = 1,
            MemoryAllocator = MemoryAllocator.Create(new MemoryAllocatorOptions { MaximumPoolSizeMegabytes = 4 })
        };
        configuration.ImageFormatsManager.SetDecoder(GifFormat.Instance,
            new GifDecoder { DecodingMode = FrameDecodingMode.First, IgnoreMetadata = true });
        return configuration;
    }

    public static RoundedThumbnail Decode(Stream stream)
    {
        var info = Image.Identify(_configuration, stream, out _)
                   ?? throw new InvalidDataException("Unrecognized thumbnail image.");
        if (Math.Max(info.Width, info.Height) > 4096)
            throw new InvalidDataException("Thumbnail source exceeds 4096 pixels per side.");

        stream.Position = 0;
        using var image = Image.Load<Rgba32>(_configuration, stream);
        if (Math.Max(image.Width, image.Height) > MaxSize)
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(MaxSize, MaxSize), Mode = ResizeMode.Max, Sampler = KnownResamplers.Triangle
            }));

        var width = image.Width;
        var height = image.Height;
        var radius = Math.Min(width * 0.2f, height / 2f);
        var pixels = new Rgba32[width * height];
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                var dy = radius - Math.Min(y, height - 1 - y) - 0.5f;
                if (dy > 0)
                    for (var x = 0; x < radius; x++)
                    {
                        var dx = radius - x - 0.5f;
                        if (dx * dx + dy * dy <= radius * radius) break;
                        row[x] = row[width - 1 - x] = default;
                    }

                // Unity raw textures start at the bottom left.
                row.CopyTo(new ImageSharp::System.Span<Rgba32>(pixels, (height - 1 - y) * width, width));
            }
        });
        return new RoundedThumbnail(width, height, pixels);
    }
}