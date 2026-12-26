using System.Net;
using System.Net.Http.Json;
using LostAndFound.Domain.Constants;
using LostAndFound.Domain.Enums;
using LostAndFound.Shared.Dtos;
using LostAndFound.Shared.Dtos.Claims;
using LostAndFound.Shared.Dtos.Items;
using LostAndFound.Shared.Dtos.Matches;
using LostAndFound.Shared.Dtos.Notifications;

namespace LostAndFound.IntegrationTests;

public class ApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiTests(ApiFactory factory) => _factory = factory;

    // ----- Authentication is required by default -----

    [Theory]
    [InlineData("GET", "api/notifications")]
    [InlineData("GET", "api/matches")]
    [InlineData("GET", "api/claims/mine")]
    [InlineData("GET", "api/items/mine")]
    [InlineData("GET", "api/auth/me")]
    [InlineData("GET", "api/claims")]
    [InlineData("POST", "api/items")]
    [InlineData("PUT", "api/items/1")]
    [InlineData("DELETE", "api/items/1")]
    [InlineData("POST", "api/items/1/claims")]
    [InlineData("POST", "api/items/1/matches")]
    [InlineData("POST", "api/matches/1/dismiss")]
    [InlineData("POST", "api/notifications/1/read")]
    [InlineData("POST", "api/items/1/images")]
    [InlineData("DELETE", "api/items/1/images/1")]
    public async Task Protected_endpoints_reject_anonymous_callers(string method, string url)
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (url.EndsWith("/images"))
            request.Content = ImageForm(TinyPng, "a.png"); // upload only accepts multipart
        else if (method is "POST" or "PUT")
            request.Content = JsonContent.Create(new { });

        var resp = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Theory]
    [InlineData("api/items")]
    [InlineData("api/categories")]
    [InlineData("api/locations")]
    public async Task Public_endpoints_allow_anonymous_callers(string url)
    {
        var resp = await _factory.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    // ----- Registration -----

    [Fact]
    public async Task Register_ignores_requested_role_and_creates_a_student()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("api/auth/register", new
        {
            fullName = "Sneaky",
            email = $"sneaky-{Guid.NewGuid():N}@test.local",
            password = ApiFactory.Password,
            role = "Admin"
        });

        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<LostAndFound.Shared.Dtos.Auth.AuthResponse>();
        Assert.Equal(new[] { Roles.Student }, body!.User.Roles);
    }

    [Fact]
    public async Task Register_with_invalid_input_returns_400()
    {
        var resp = await _factory.CreateClient().PostAsJsonAsync("api/auth/register", new { fullName = "", email = "not-an-email", password = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Admin_is_seeded_from_configuration()
    {
        var (_, auth) = await _factory.LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        Assert.Contains(Roles.Admin, auth.User.Roles);
    }

    // ----- Items -----

    [Fact]
    public async Task Contact_info_is_hidden_from_anonymous_users_only()
    {
        var (owner, _) = await _factory.CreateUserAsync();
        var item = await _factory.CreateItemAsync(owner, ItemType.Found);

        var anon = await _factory.CreateClient().GetFromJsonAsync<ItemDto>($"api/items/{item.Id}");
        var authed = await owner.GetFromJsonAsync<ItemDto>($"api/items/{item.Id}");

        Assert.Null(anon!.ContactInfo);
        Assert.Equal("0240000000", authed!.ContactInfo);
    }

    [Fact]
    public async Task Page_size_is_capped()
    {
        var page = await _factory.CreateClient().GetFromJsonAsync<PagedResult<ItemDto>>("api/items?pageSize=100000");
        Assert.Equal(ItemSearchParameters.MaxPageSize, page!.PageSize);
    }

    [Fact]
    public async Task Users_cannot_edit_or_delete_others_items_but_staff_can()
    {
        var (owner, _) = await _factory.CreateUserAsync();
        var (other, _) = await _factory.CreateUserAsync();
        var (staff, _) = await _factory.CreateUserAsync(Roles.Staff);
        var item = await _factory.CreateItemAsync(owner, ItemType.Lost);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"api/items/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.DeleteAsync($"api/items/{item.Id}")).StatusCode);
    }

    [Fact]
    public async Task Item_with_matches_can_be_deleted()
    {
        var (loser, _) = await _factory.CreateUserAsync();
        var (finder, _) = await _factory.CreateUserAsync();
        var lost = await _factory.CreateItemAsync(loser, ItemType.Lost, "Blue water bottle");
        await _factory.CreateItemAsync(finder, ItemType.Found, "Blue water bottle");

        var matches = await (await loser.PostAsync($"api/items/{lost.Id}/matches", null))
            .Content.ReadFromJsonAsync<List<MatchDto>>();
        Assert.NotEmpty(matches!);

        Assert.Equal(HttpStatusCode.OK, (await loser.DeleteAsync($"api/items/{lost.Id}")).StatusCode);
    }

    // ----- Claims -----

    [Fact]
    public async Task Cannot_claim_own_item()
    {
        var (owner, _) = await _factory.CreateUserAsync();
        var item = await _factory.CreateItemAsync(owner, ItemType.Found);

        var resp = await owner.PostAsJsonAsync($"api/items/{item.Id}/claims", new CreateClaimRequest { VerificationAnswer = "red" });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Duplicate_claim_returns_409_not_500()
    {
        var (finder, _) = await _factory.CreateUserAsync();
        var (claimant, _) = await _factory.CreateUserAsync();
        var item = await _factory.CreateItemAsync(finder, ItemType.Found);
        var claim = new CreateClaimRequest { VerificationAnswer = "red" };

        Assert.Equal(HttpStatusCode.OK, (await claimant.PostAsJsonAsync($"api/items/{item.Id}/claims", claim)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await claimant.PostAsJsonAsync($"api/items/{item.Id}/claims", claim)).StatusCode);
    }

    [Fact]
    public async Task All_claims_list_is_staff_only_and_reachable_at_api_claims()
    {
        var (student, _) = await _factory.CreateUserAsync();
        var (staff, _) = await _factory.CreateUserAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("api/claims")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("api/claims")).StatusCode);
    }

    [Fact]
    public async Task Review_flow_sets_reviewer_and_keeps_item_claimed()
    {
        var (finder, _) = await _factory.CreateUserAsync();
        var (a, _) = await _factory.CreateUserAsync();
        var (b, _) = await _factory.CreateUserAsync();
        var (staff, _) = await _factory.CreateUserAsync(Roles.Staff);
        var item = await _factory.CreateItemAsync(finder, ItemType.Found);

        var claimA = await (await a.PostAsJsonAsync($"api/items/{item.Id}/claims", new CreateClaimRequest { VerificationAnswer = "red" }))
            .Content.ReadFromJsonAsync<ClaimDto>();
        var claimB = await (await b.PostAsJsonAsync($"api/items/{item.Id}/claims", new CreateClaimRequest { VerificationAnswer = "blue" }))
            .Content.ReadFromJsonAsync<ClaimDto>();

        // "Pending" is not a valid review outcome.
        var invalid = await staff.PostAsJsonAsync($"api/claims/{claimA!.Id}/review", new ReviewClaimRequest { Status = ClaimStatus.Pending });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var approved = await (await staff.PostAsJsonAsync($"api/claims/{claimA.Id}/review", new ReviewClaimRequest { Status = ClaimStatus.Approved }))
            .Content.ReadFromJsonAsync<ClaimDto>();
        Assert.Equal("Test User", approved!.ReviewedByName);

        // Rejecting the other claim afterwards must not reopen the item.
        var reject = await staff.PostAsJsonAsync($"api/claims/{claimB!.Id}/review", new ReviewClaimRequest { Status = ClaimStatus.Rejected });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        var after = await finder.GetFromJsonAsync<ItemDto>($"api/items/{item.Id}");
        Assert.Equal(ItemStatus.Claimed, after!.Status);
        Assert.Equal(2, after.ClaimCount);
    }

    // ----- Matches -----

    [Fact]
    public async Task Match_notification_goes_to_the_other_party_and_dismissed_matches_stay_hidden()
    {
        var (loser, _) = await _factory.CreateUserAsync();
        var (finder, _) = await _factory.CreateUserAsync();
        await _factory.CreateItemAsync(loser, ItemType.Lost, "Silver HP laptop");
        var found = await _factory.CreateItemAsync(finder, ItemType.Found, "Silver HP laptop");

        // The finder runs matching on their found item; the loser should be notified, not the finder.
        var matches = await (await finder.PostAsync($"api/items/{found.Id}/matches", null))
            .Content.ReadFromJsonAsync<List<MatchDto>>();
        Assert.Single(matches!);

        var loserNotes = await loser.GetFromJsonAsync<List<NotificationDto>>("api/notifications");
        var finderNotes = await finder.GetFromJsonAsync<List<NotificationDto>>("api/notifications");
        Assert.Contains(loserNotes!, n => n.Title == "Possible match found");
        Assert.DoesNotContain(finderNotes!, n => n.Title == "Possible match found");

        await loser.PostAsync($"api/matches/{matches![0].Id}/dismiss", null);
        var remaining = await loser.GetFromJsonAsync<List<MatchDto>>("api/matches");
        Assert.Empty(remaining!);
    }

    // ----- Images -----

    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static MultipartFormDataContent ImageForm(byte[] bytes, string name)
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", name);
        return form;
    }

    [Fact]
    public async Task Only_the_owner_can_upload_images_and_content_is_checked()
    {
        var (owner, _) = await _factory.CreateUserAsync();
        var (other, _) = await _factory.CreateUserAsync();
        var item = await _factory.CreateItemAsync(owner, ItemType.Found);

        var foreign = await other.PostAsync($"api/items/{item.Id}/images", ImageForm(TinyPng, "a.png"));
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);

        var fake = await owner.PostAsync($"api/items/{item.Id}/images", ImageForm("not an image"u8.ToArray(), "evil.png"));
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
    }

    [Fact]
    public async Task Deleting_an_image_removes_the_file_from_disk()
    {
        var (owner, _) = await _factory.CreateUserAsync();
        var item = await _factory.CreateItemAsync(owner, ItemType.Found);

        var upload = await owner.PostAsync($"api/items/{item.Id}/images", ImageForm(TinyPng, "photo.png"));
        upload.EnsureSuccessStatusCode();
        var image = (await upload.Content.ReadFromJsonAsync<ImageDto>())!;

        var file = Path.Combine(_factory.ContentRoot, "wwwroot", image.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(file));

        Assert.Equal(HttpStatusCode.OK, (await owner.DeleteAsync($"api/items/{item.Id}/images/{image.Id}")).StatusCode);
        Assert.False(File.Exists(file));
    }
}
