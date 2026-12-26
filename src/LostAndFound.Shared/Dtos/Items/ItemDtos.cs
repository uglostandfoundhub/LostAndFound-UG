using System.ComponentModel.DataAnnotations;
using LostAndFound.Domain.Enums;

namespace LostAndFound.Shared.Dtos.Items;

public class ItemDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ItemType Type { get; set; }
    public ItemStatus Status { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int LocationId { get; set; }
    public string LocationName { get; set; } = string.Empty;
    public string ReportedById { get; set; } = string.Empty;
    public string ReportedByName { get; set; } = string.Empty;
    public DateTime DateOccurred { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? VerificationQuestion { get; set; }
    /// <summary>Only returned to signed-in users.</summary>
    public string? ContactInfo { get; set; }
    public string? PrimaryImage { get; set; }
    public int ClaimCount { get; set; }
}

public class CreateItemRequest
{
    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [EnumDataType(typeof(ItemType))]
    public ItemType Type { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please select a category.")]
    public int CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please select a location.")]
    public int LocationId { get; set; }

    public DateTime DateOccurred { get; set; }

    [MaxLength(300)]
    public string? VerificationQuestion { get; set; }

    [MaxLength(200)]
    public string? ContactInfo { get; set; }
}

public class UpdateItemRequest
{
    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Please select a category.")]
    public int CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please select a location.")]
    public int LocationId { get; set; }

    public DateTime DateOccurred { get; set; }

    [MaxLength(300)]
    public string? VerificationQuestion { get; set; }

    [MaxLength(200)]
    public string? ContactInfo { get; set; }
}

public class ItemSearchParameters
{
    public const int MaxPageSize = 100;

    private int _page = 1;
    private int _pageSize = 20;

    public ItemType? Type { get; set; }
    public ItemStatus? Status { get; set; }
    public int? CategoryId { get; set; }
    public int? LocationId { get; set; }

    [MaxLength(100)]
    public string? SearchTerm { get; set; }

    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }

    public int Page
    {
        get => _page;
        set => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = Math.Clamp(value, 1, MaxPageSize);
    }
}
