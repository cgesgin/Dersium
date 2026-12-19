using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolPlatform.Modules.Site.Domain;
using SchoolPlatform.Modules.Site.Persistence;
using SchoolPlatform.Tests.Infrastructure;

namespace SchoolPlatform.Tests.Site;

public sealed class ContactTests(PlatformApiFactory factory)
{
    private const string Url = "/api/site/contact";

    private static object Form(
        string? email = null,
        Guid? key = null,
        string message = "Okulumuz için tanıtım görüşmesi yapmak istiyoruz.",
        string? phone = "0532 111 22 33",
        string topic = "intro",
        bool kvkk = true) => new
    {
        fullName = "Ayşe Yılmaz",
        email = email ?? UniqueEmail(),
        schoolName = "Bilgi Koleji",
        phone,
        topic,
        message,
        kvkkAccepted = kvkk,
        submissionKey = key ?? Guid.NewGuid(),
    };

    private static string UniqueEmail() => $"iletisim-{Guid.NewGuid():N}@okul.test";

    private Task<List<ContactMessage>> MessagesFromAsync(string email) =>
        factory.WithServicesAsync(sp => sp.GetRequiredService<SiteDbContext>().ContactMessages
            .AsNoTracking().Where(m => m.Email == email).ToListAsync());

    [Fact]
    public async Task Valid_message_is_stored_and_forwarded_to_the_inbox()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();
        var key = Guid.NewGuid();

        using var response = await browser.PostJsonAsync(Url, Form(email, key, phone: "+90 532 111 2233"));

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.OK);
        Assert.True(json.TryGetProperty("submittedAtUtc", out _));
        Assert.Equal(["submittedAtUtc"], json.EnumerateObject().Select(p => p.Name));
        var stored = Assert.Single(await MessagesFromAsync(email));
        Assert.Equal(key, stored.SubmissionKey);
        Assert.Equal("Ayşe Yılmaz", stored.FullName);
        Assert.Equal("0532 111 22 33", stored.Phone);
        Assert.Equal("intro", stored.Topic);
        Assert.Equal(64, stored.Fingerprint.Length);
        var forwarded = Assert.Single(factory.Mail.To(PlatformApiFactory.ContactInbox), m => m.TextBody.Contains(email, StringComparison.Ordinal));
        Assert.Contains("Tanıtım ve bilgi", forwarded.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Optional_fields_may_be_left_empty()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();

        using var response = await browser.PostJsonAsync(Url, new
        {
            fullName = "Ali Veli",
            email,
            schoolName = "",
            phone = "",
            topic = "other",
            message = "Kısa bir sorum olacaktı, dönüş yapabilir misiniz?",
            kvkkAccepted = true,
            submissionKey = Guid.NewGuid(),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await MessagesFromAsync(email));
        Assert.Null(stored.SchoolName);
        Assert.Null(stored.Phone);
    }

    [Fact]
    public async Task Message_without_csrf_token_is_rejected_and_not_stored()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();

        using var response = await browser.PostJsonAsync(Url, Form(email), csrfToken: "");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest, "csrf_invalid");
        Assert.Empty(await MessagesFromAsync(email));
    }

    [Fact]
    public async Task Every_field_is_validated_on_the_server()
    {
        using var browser = factory.CreateBrowser();

        using var response = await browser.PostJsonAsync(Url, new
        {
            fullName = " ",
            email = "gecersiz-adres",
            schoolName = new string('x', 201),
            phone = "12",
            topic = "bilinmeyen",
            message = "kısa",
            kvkkAccepted = false,
        });

        var json = await HttpAssert.JsonAsync(response, HttpStatusCode.BadRequest);
        var errors = json.GetProperty("errors");
        foreach (var field in new[] { "fullName", "email", "schoolName", "phone", "topic", "message", "kvkkAccepted", "submissionKey" })
        {
            Assert.True(errors.TryGetProperty(field, out _), $"{field} hatası bekleniyordu.");
        }
    }

    [Fact]
    public async Task Control_characters_and_overlong_messages_are_rejected()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();

        using var control = await browser.PostJsonAsync(Url, Form(email, message: "Merhaba\u0007 dünya, bu bir denemedir."));
        using var tooLong = await browser.PostJsonAsync(Url, Form(email, message: new string('a', ContactMessage.MessageMaxLength + 1)));

        Assert.True((await HttpAssert.JsonAsync(control, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("message", out _));
        Assert.True((await HttpAssert.JsonAsync(tooLong, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("message", out _));
        Assert.Empty(await MessagesFromAsync(email));
    }

    [Fact]
    public async Task Repeated_submission_key_stores_the_message_once()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();
        var form = Form(email, Guid.NewGuid());

        using var first = await browser.PostJsonAsync(Url, form);
        using var second = await browser.PostJsonAsync(Url, form);

        var a = await HttpAssert.JsonAsync(first, HttpStatusCode.OK);
        var b = await HttpAssert.JsonAsync(second, HttpStatusCode.OK);
        Assert.Equal(a.GetProperty("submittedAtUtc").GetString(), b.GetProperty("submittedAtUtc").GetString());
        Assert.Single(await MessagesFromAsync(email));
    }

    [Fact]
    public async Task Same_text_from_the_same_address_is_not_stored_twice()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();

        using var first = await browser.PostJsonAsync(Url, Form(email, message: "Aynı mesajı iki kez gönderiyorum."));
        using var second = await browser.PostJsonAsync(Url, Form(email.ToUpperInvariant(), message: "Aynı   mesajı iki kez\ngönderiyorum."));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Single(await MessagesFromAsync(email));
    }

    [Fact]
    public async Task One_address_can_send_only_a_few_messages_per_hour()
    {
        using var browser = factory.CreateBrowser();
        var email = UniqueEmail();

        for (var i = 1; i <= 5; i++)
        {
            using var accepted = await browser.PostJsonAsync(Url, Form(email, message: $"Farklı bir soru, numara {i}."));
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        }

        using var rejected = await browser.PostJsonAsync(Url, Form(email, message: "Altıncı mesaj artık kabul edilmemeli."));

        await HttpAssert.ProblemAsync(rejected, (HttpStatusCode)429, "too_many_messages");
        Assert.Equal(5, (await MessagesFromAsync(email)).Count);
    }

    [Fact]
    public async Task Contact_form_is_rate_limited_per_client()
    {
        await using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Security:PublicFormRateLimitPermits", "2");
            builder.UseSetting("Security:PublicFormRateLimitWindowSeconds", "3600");
        });
        using var browser = new TestBrowser(limited);
        var token = await browser.GetCsrfTokenAsync();

        using var first = await browser.PostJsonAsync(Url, Form(), token);
        using var second = await browser.PostJsonAsync(Url, Form(), token);
        using var third = await browser.PostJsonAsync(Url, Form(), token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        await HttpAssert.ProblemAsync(third, (HttpStatusCode)429, "too_many_requests");
    }
}
