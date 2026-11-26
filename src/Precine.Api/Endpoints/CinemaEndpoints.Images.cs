using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Persistence;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;

namespace Precine.Api.Endpoints;
public static partial class CinemaEndpoints
{
    private static void MapImages(RouteGroupBuilder g)
    {
        g.MapPost("/media/images", UploadImage).RequireAuthorization("MediaUpload");
    }

    private static async Task<IResult> UploadImage(HttpRequest request, PrecineDbContext db, IWebHostEnvironment env, TimeProvider clock, CancellationToken ct)
    {
        // Parse multipart manually to avoid binding IFormFile and its cookie-oriented antiforgery requirement: auth uses bearer tokens.
        if (!request.HasFormContentType || request.ContentLength > 6 * 1024 * 1024)
        {
            Fail(400, "INVALID_IMAGE", "Upload one JPEG, PNG or WebP image <=5MiB.");
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            Fail(400, "INVALID_IMAGE", "Invalid multipart content.");
            throw;
        }

        var file = form.Files.GetFile("file");
        if (file == null || form.Files.Count != 1 || file.Length < 1 || file.Length > 5 * 1024 * 1024)
            Fail(400, "INVALID_IMAGE", "Upload one JPEG, PNG or WebP image <=5MiB.");
        using var memory = new MemoryStream();
        await file!.CopyToAsync(memory, ct);
        memory.Position = 0;
        IImageFormat format;
        ImageInfo info;
        try
        {
            format = await Image.DetectFormatAsync(memory, ct);
            memory.Position = 0;
            info = await Image.IdentifyAsync(memory, ct);
        }
        catch (Exception ex)when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            Fail(400, "INVALID_IMAGE", "Image content cannot be decoded.");
            throw;
        }

        if (format.Name.ToUpperInvariant() is not ("JPEG" or "PNG" or "WEBP") || info.Width < 1 || info.Height < 1 || info.Width > 8000 || info.Height > 8000 || (long)info.Width * info.Height > 20000000)
            Fail(400, "INVALID_IMAGE", "Supported image dimensions: <=8000 per side and <=20 million pixels.");
        memory.Position = 0;
        Image decoded;
        try
        {
            decoded = await Image.LoadAsync(new DecoderOptions { MaxFrames = 1 }, memory, ct);
        }
        catch (Exception ex)when (ex is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            Fail(400, "INVALID_IMAGE", "Image content cannot be decoded.");
            throw;
        }

        using (decoded)
        {
            decoded.Metadata.ExifProfile = null;
            decoded.Metadata.IccProfile = null;
            decoded.Metadata.XmpProfile = null;
            string extension = format.Name.ToUpperInvariant() switch
            {
                "JPEG" => ".jpg",
                "PNG" => ".png",
                _ => ".webp"
            };
            string name = Guid.NewGuid().ToString("N") + extension;
            string directory = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "media", "uploads");
            Directory.CreateDirectory(directory);
            string final = Path.Combine(directory, name), temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                IImageEncoder encoder = format.Name.ToUpperInvariant() switch
                {
                    "JPEG" => new JpegEncoder
                    {
                        Quality = 90
                    },
                    "PNG" => new PngEncoder(),
                    _ => new WebpEncoder
                    {
                        Quality = 90
                    }
                };
                await decoded.SaveAsync(temporary, encoder, ct);
                File.Move(temporary, final);
                string path = "/media/uploads/" + name;
                db.UploadedImages.Add(new UploadedImage { Path = path, CreatedAtUtc = clock.GetUtcNow().UtcDateTime });
                await db.SaveChangesAsync(ct);
                return Results.Created(path, new { path });
            }
            catch
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
                if (File.Exists(final))
                    File.Delete(final);
                throw;
            }
        }
    }
}
