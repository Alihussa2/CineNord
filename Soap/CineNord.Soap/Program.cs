using CineNord.Soap.Contracts;
using CineNord.Soap.Data;
using CineNord.Soap.Services;
using Microsoft.EntityFrameworkCore;
using SoapCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<SoapDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSoapCore();
builder.Services.AddScoped<IBookingService, BookingService>();

var app = builder.Build();

// Opret tabeller og testdata ved opstart
using (var scope = app.Services.CreateScope())
{
    await SeedData.InitializeAsync(scope.ServiceProvider.GetRequiredService<SoapDbContext>());
}

// Sikkerhedsheaders paa alle svar.
// - Content-Security-Policy: browseren maa ikke koere scripts eller indlejre svaret (XSS, clickjacking)
// - X-Content-Type-Options: browseren maa ikke gaette en anden content type end text/xml
app.Use(async (context, next) =>
{
    context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next();
});

// CSRF: API'et bruger ingen cookies eller sessions, saa en browser har ingen login-oplysninger,
// den automatisk kan sende med. Et SOAP-kald kraever desuden en POST med text/xml og en
// SOAPAction-header. Den header goer requesten "ikke-simpel", saa browseren sender en
// CORS-preflight, og da API'et ikke tillader andre origins (ingen CORS-politik), bliver den afvist.

// WSDL: http://localhost:5102/BookingService.asmx?wsdl
// Cast fordi WebApplication har to UseSoapEndpoint-overloads (ellers "ambiguous call")
((IEndpointRouteBuilder)app).UseSoapEndpoint<IBookingService>(
    "/BookingService.asmx", new SoapEncoderOptions(), SoapSerializer.DataContractSerializer);

app.MapGet("/health", async (SoapDbContext db) => new { postgres = await db.Database.CanConnectAsync() });

app.Run();
