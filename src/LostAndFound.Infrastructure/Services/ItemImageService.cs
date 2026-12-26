using LostAndFound.Domain.Entities;
using LostAndFound.Infrastructure.Data;
using LostAndFound.Shared.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace LostAndFound.Infrastructure.Services;

public interface IItemImageService
{
    Task<Result<ImageDto>> UploadAsync(int itemId, string fileName, Stream content, long length, bool isPrimary,
        string userId, bool isStaffOrAdmin = false, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ImageDto>>> GetForItemAsync(int itemId, CancellationToken ct = default);
    Task<Result> DeleteAsync(int itemId, int imageId, string userId, bool isStaffOrAdmin = false, CancellationToken ct = default);

    /// <summary>Deletes a stored image file given its public path (e.g. "/uploads/abc.jpg"). Missing files are ignored.</summary>
    void DeleteFile(string publicPath);
}

public class ItemImageService : IItemImageService
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private const string UploadsFolder = "uploads";

    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;

    // Extension -> accepted leading "magic" bytes for that format.
    private static readonly Dictionary<string, byte[][]> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".jpeg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".png"] = new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A } },
        [".gif"] = new[] { "GIF87a"u8.ToArray(), "GIF89a"u8.ToArray() },
        [".webp"] = new[] { "RIFF"u8.ToArray() } // followed by size and "WEBP" at offset 8, checked below
    };

    public ItemImageService(ApplicationDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    private string UploadsDirectory => Path.Combine(_env.ContentRootPath, "wwwroot", UploadsFolder);

    public async Task<Result<ImageDto>> UploadAsync(int itemId, string fileName, Stream content, long length, bool isPrimary,
        string userId, bool isStaffOrAdmin = false, CancellationToken ct = default)
    {
        var item = await _db.Items.FirstOrDefaultAsync(i => i.Id == itemId, ct);
        if (item is null) return Result<ImageDto>.Fail("Item not found", 404);
        if (item.ReportedById != userId && !isStaffOrAdmin)
            return Result<ImageDto>.Fail("You can only add images to your own reports", 403);

        if (length <= 0) return Result<ImageDto>.Fail("No file provided.", 400);
        if (length > MaxFileSizeBytes) return Result<ImageDto>.Fail("Image must be 5 MB or smaller.", 400);

        var ext = Path.GetExtension(fileName);
        if (!Signatures.ContainsKey(ext)) return Result<ImageDto>.Fail("Unsupported image type.", 400);

        // Buffer the file so the content can be checked before anything is written to disk.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxFileSizeBytes) return Result<ImageDto>.Fail("Image must be 5 MB or smaller.", 400);
        if (!HasValidSignature(ext, buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))
            return Result<ImageDto>.Fail("The file content does not match its image type.", 400);

        Directory.CreateDirectory(UploadsDirectory);
        var storedName = $"{Guid.NewGuid()}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(UploadsDirectory, storedName);

        buffer.Position = 0;
        await using (var fs = File.Create(fullPath))
        {
            await buffer.CopyToAsync(fs, ct);
        }

        var hasImages = await _db.ItemImages.AnyAsync(i => i.ItemId == itemId, ct);
        var makePrimary = isPrimary || !hasImages;
        if (makePrimary && hasImages)
        {
            // Only one primary image per item.
            var currentPrimaries = await _db.ItemImages.Where(i => i.ItemId == itemId && i.IsPrimary).ToListAsync(ct);
            foreach (var p in currentPrimaries) p.IsPrimary = false;
        }

        var image = new ItemImage
        {
            ItemId = itemId,
            FilePath = $"/{UploadsFolder}/{storedName}",
            FileName = Truncate(Path.GetFileName(fileName), 200),
            IsPrimary = makePrimary
        };

        _db.ItemImages.Add(image);
        await _db.SaveChangesAsync(ct);

        return Result<ImageDto>.Ok(Map(image));
    }

    public async Task<Result<IReadOnlyList<ImageDto>>> GetForItemAsync(int itemId, CancellationToken ct = default)
    {
        var images = await _db.ItemImages
            .Where(i => i.ItemId == itemId)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);
        return Result<IReadOnlyList<ImageDto>>.Ok(images.Select(Map).ToList());
    }

    public async Task<Result> DeleteAsync(int itemId, int imageId, string userId, bool isStaffOrAdmin = false, CancellationToken ct = default)
    {
        var image = await _db.ItemImages
            .Include(i => i.Item)
            .FirstOrDefaultAsync(i => i.Id == imageId && i.ItemId == itemId, ct);
        if (image is null) return Result.Fail("Image not found", 404);
        if (image.Item.ReportedById != userId && !isStaffOrAdmin)
            return Result.Fail("You can only delete images from your own reports", 403);

        _db.ItemImages.Remove(image);

        if (image.IsPrimary)
        {
            // Promote another image so the item keeps a primary picture.
            var next = await _db.ItemImages
                .Where(i => i.ItemId == itemId && i.Id != imageId)
                .OrderBy(i => i.Id)
                .FirstOrDefaultAsync(ct);
            if (next is not null) next.IsPrimary = true;
        }

        await _db.SaveChangesAsync(ct);
        DeleteFile(image.FilePath);
        return Result.Ok();
    }

    public void DeleteFile(string publicPath)
    {
        if (string.IsNullOrWhiteSpace(publicPath)) return;

        // Only ever touch files directly inside the uploads directory.
        var name = Path.GetFileName(publicPath);
        if (string.IsNullOrEmpty(name)) return;

        var fullPath = Path.Combine(UploadsDirectory, name);
        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch (IOException)
        {
            // A leftover file is not worth failing the request over.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static bool HasValidSignature(string ext, ReadOnlySpan<byte> data)
    {
        foreach (var sig in Signatures[ext])
        {
            if (!data.StartsWith(sig)) continue;
            if (ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
                return data.Length >= 12 && data.Slice(8, 4).SequenceEqual("WEBP"u8);
            return true;
        }
        return false;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static ImageDto Map(ItemImage i) => new()
    {
        Id = i.Id,
        ItemId = i.ItemId,
        FilePath = i.FilePath,
        FileName = i.FileName,
        IsPrimary = i.IsPrimary,
        UploadedAt = i.UploadedAt
    };
}
