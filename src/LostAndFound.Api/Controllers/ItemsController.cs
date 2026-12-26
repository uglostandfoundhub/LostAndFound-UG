using LostAndFound.Infrastructure.Services;
using LostAndFound.Shared.Dtos.Items;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LostAndFound.Api.Controllers;

public class ItemsController : ApiControllerBase
{
    private readonly IItemService _items;

    public ItemsController(IItemService items) => _items = items;

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Search([FromQuery] ItemSearchParameters parameters)
    {
        var result = await _items.SearchAsync(parameters);
        if (result.Succeeded && !IsAuthenticated)
            foreach (var item in result.Data!.Items) HidePrivateFields(item);
        return ToAction(result);
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine() =>
        ToAction(await _items.GetForOwnerAsync(CurrentUserId!));

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(int id)
    {
        var result = await _items.GetByIdAsync(id);
        if (result.Succeeded && !IsAuthenticated) HidePrivateFields(result.Data!);
        return ToAction(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateItemRequest request) =>
        ToAction(await _items.CreateAsync(request, CurrentUserId!));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateItemRequest request) =>
        ToAction(await _items.UpdateAsync(id, request, CurrentUserId!, IsStaffOrAdmin));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        ToAction(await _items.DeleteAsync(id, CurrentUserId!, IsStaffOrAdmin));

    /// <summary>Contact details are only shown to signed-in users.</summary>
    private static void HidePrivateFields(ItemDto item) => item.ContactInfo = null;
}
