using LostAndFound.Domain.Constants;
using LostAndFound.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LostAndFound.Api.Controllers;

/// <summary>
/// Base for all API controllers. Every endpoint requires an authenticated user
/// unless the action opts out with [AllowAnonymous].
/// </summary>
[ApiController]
[Authorize]
[Route("api/[controller]")]
public abstract class ApiControllerBase : ControllerBase
{
    protected string? CurrentUserId =>
        User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

    protected bool IsAuthenticated => User.Identity?.IsAuthenticated == true;

    protected bool IsStaffOrAdmin => User.IsInRole(Roles.Staff) || User.IsInRole(Roles.Admin);

    protected IActionResult ToAction(Result result) =>
        result.Succeeded ? Ok(new { success = true }) : StatusCode(result.StatusCode, new { error = result.Error });

    protected IActionResult ToAction<T>(Result<T> result) =>
        result.Succeeded ? Ok(result.Data) : StatusCode(result.StatusCode, new { error = result.Error });
}
