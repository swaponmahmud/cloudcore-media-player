using System;
using System.IO;

namespace CloudCoreMediaPlayer;

public static class MediaSamples
{
    private const int Rate = 48_000, Block = 4, BytesPerSecond = Rate * Block;
    private const int Width = 320, Height = 180, Fps = 10, Seconds = 6;

    public static void Create(string directory)
    {
        Directory.CreateDirectory(directory);
        using (var wav = new BinaryWriter(File.Create(Path.Combine(directory, "sample.wav"))))
        {
            const int size = BytesPerSecond * 4;
            wav.Write("RIFF"u8);
            wav.Write(36 + size);
            wav.Write("WAVEfmt "u8);
            wav.Write(16);
            WritePcm(wav);
            wav.Write("data"u8);
            wav.Write(size);
            wav.Write(new byte[size]);
        }

        File.WriteAllText(Path.Combine(directory, "sample.srt"),
            "1\r\n00:00:00,100 --> 00:00:02,900\r\nFirst cue\r\n\r\n" +
            "2\r\n00:00:03,000 --> 00:00:05,900\r\nSecond cue\r\n\r\n");
        using var avi = new BinaryWriter(File.Create(Path.Combine(directory, "sample.avi")));
        WriteVideo(avi);
    }

    private static void WritePcm(BinaryWriter writer)
    {
        writer.Write((short)1); // PCM
        writer.Write((short)2); // stereo
        writer.Write(Rate);
        writer.Write(BytesPerSecond);
        writer.Write((short)Block);
        writer.Write((short)16);
    }

    private static void WriteVideo(BinaryWriter writer)
    {
        const int frames = Seconds * Fps, imageSize = Width * Height * 3;
        const int audioSize = BytesPerSecond / Fps, pairSize = imageSize + audioSize + 16;
        var pixels = new byte[imageSize];
        var silence = new byte[audioSize];

        void Fields(params int[] values)
        {
            foreach (int value in values) writer.Write(value);
        }

        void Chunk(string id, Action write)
        {
            writer.Write(id.ToCharArray());
            var stream = writer.BaseStream;
            long sizeOffset = stream.Position;
            writer.Write(0);
            write();
            long end = stream.Position;
            stream.Position = sizeOffset;
            writer.Write(checked((int)(end - sizeOffset - 4)));
            stream.Position = end;
        }

        void Header()
        {
            writer.Write("hdrl"u8);
            Chunk("avih", () => Fields(1_000_000 / Fps, pairSize * Fps, 0, 0x110,
                frames, 0, 2, imageSize, Width, Height, 0, 0, 0, 0));
            Chunk("LIST", () =>
            {
                writer.Write("strl"u8);
                Chunk("strh", () =>
                {
                    writer.Write("vidsDIB "u8);
                    Fields(0, 0, 0, 1, Fps, 0, frames, imageSize, -1, 0, 0, Width | (Height << 16));
                });
                Chunk("strf", () => Fields(40, Width, Height, 1 | (24 << 16), 0, imageSize, 0, 0, 0, 0));
            });
            Chunk("LIST", () =>
            {
                writer.Write("strl"u8);
                Chunk("strh", () =>
                {
                    writer.Write("auds"u8);
                    Fields(0, 0, 0, 0, Block, BytesPerSecond, 0, Rate * Seconds, audioSize, -1, Block, 0, 0);
                });
                Chunk("strf", () => WritePcm(writer));
            });
        }

        void Movie()
        {
            writer.Write("movi"u8);
            for (int frame = 0; frame < frames; frame++)
            {
                // A bright vertical bar moves left to right over a dark blue background.
                int left = frame * (Width - 24) / (frames - 1);
                for (int x = 0; x < Width; x++)
                {
                    bool bar = x >= left && x < left + 24;
                    pixels[x * 3] = bar ? (byte)226 : (byte)72;
                    pixels[x * 3 + 1] = bar ? (byte)220 : (byte)38;
                    pixels[x * 3 + 2] = bar ? (byte)48 : (byte)16;
                }
                for (int row = 1; row < Height; row++)
                    Buffer.BlockCopy(pixels, 0, pixels, row * Width * 3, Width * 3);
                writer.Write("00db"u8);
                writer.Write(imageSize);
                writer.Write(pixels);
                writer.Write("01wb"u8);
                writer.Write(audioSize);
                writer.Write(silence);
            }
        }

        Chunk("RIFF", () =>
        {
            writer.Write("AVI "u8);
            Chunk("LIST", Header);
            Chunk("LIST", Movie);
            Chunk("idx1", () =>
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    int offset = 4 + frame * pairSize; // Relative to the movi FourCC.
                    writer.Write("00db"u8);
                    Fields(0x10, offset, imageSize);
                    writer.Write("01wb"u8);
                    Fields(0x10, offset + 8 + imageSize, audioSize);
                }
            });
        });
    }
}
