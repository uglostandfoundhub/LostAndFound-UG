using LostAndFound.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LostAndFound.Api.Controllers;

[Route("api/items/{itemId:int}/images")]
public class ImagesController : ApiControllerBase
{
    private readonly IItemImageService _images;

    public ImagesController(IItemImageService images) => _images = images;

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetForItem(int itemId) =>
        ToAction(await _images.GetForItemAsync(itemId));

    [HttpPost]
    [RequestSizeLimit(ItemImageService.MaxFileSizeBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(int itemId, IFormFile? file, [FromQuery] bool isPrimary = false)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "No file provided." });

        await using var stream = file.OpenReadStream();
        return ToAction(await _images.UploadAsync(
            itemId, file.FileName, stream, file.Length, isPrimary, CurrentUserId!, IsStaffOrAdmin));
    }

    [HttpDelete("{imageId:int}")]
    public async Task<IActionResult> Delete(int itemId, int imageId) =>
        ToAction(await _images.DeleteAsync(itemId, imageId, CurrentUserId!, IsStaffOrAdmin));
}
