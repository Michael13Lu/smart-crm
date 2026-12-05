namespace SmartCRM.Core.Entities;

/// <summary>
/// The catalogue every database starts with. No prices: only the user knows them, so they are filled in on the Offers screen.
/// Fixed ids so the seed stays stable.
/// </summary>
public static class ServiceOfferDefaults
{
    private static readonly DateTime Created = new(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);

    public static ServiceOffer[] All =>
    [
        new()
        {
            Id = new("7a2b3c40-0000-4000-8000-000000000001"), Name = "One-page website", SortOrder = 1, CreatedAt = Created, Days = 7,
            Description = "A fast mobile page: services, prices, photos, map, WhatsApp and call buttons, linked from the Google profile.",
            Solves = "NoWebsite,Unreachable",
        },
        new()
        {
            Id = new("7a2b3c40-0000-4000-8000-000000000002"), Name = "Online booking with reminders", SortOrder = 2, CreatedAt = Created, Days = 10,
            Description = "Clients book a free slot themselves; automatic WhatsApp/SMS reminders cut no-shows and phone calls.",
            Solves = "NoBooking",
        },
        new()
        {
            Id = new("7a2b3c40-0000-4000-8000-000000000003"), Name = "WhatsApp button and contact form", SortOrder = 3, CreatedAt = Created, Days = 2,
            Description = "A WhatsApp button and a short form on the existing site, so visitors can reach the business in one tap.",
            Solves = "NoWhatsApp,NoContactForm",
        },
        new()
        {
            Id = new("7a2b3c40-0000-4000-8000-000000000004"), Name = "Website refresh", SortOrder = 4, CreatedAt = Created, Days = 14,
            Description = "The old site rebuilt for phones, with HTTPS and up-to-date content, keeping what already works.",
            Solves = "NotMobile,Outdated,NoHttps",
        },
    ];
}
