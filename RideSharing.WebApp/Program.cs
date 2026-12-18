using System.Globalization;
using System.Text;
using RideSharing.Application.Services;
using RideSharing.Domain.Entities;
using RideSharing.Domain.Exceptions;
using RideSharing.Domain.Interfaces;
using RideSharing.Domain.ValueObjects;
using RideSharing.Infrastructure.External;
using RideSharing.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var solutionRoot = ResolveSolutionRoot(app.Environment.ContentRootPath);
var dataDir = Path.Combine(solutionRoot, "data");
Directory.CreateDirectory(dataDir);

var dbPath = Path.Combine(dataDir, "rides_db.json");
var ratesPath = Path.Combine(dataDir, "rates.json");

IRateProvider rateProvider = new JsonFileRateProvider(ratesPath);
_ = new JsonRideRepository(dbPath);
var service = new RideService(rateProvider);

SeedInitialDataIfEmpty(service);

app.MapGet("/", (HttpContext ctx) =>
{
    var message = ctx.Request.Query["msg"].ToString();
    var isError = ctx.Request.Query["err"].ToString() == "1";
    var html = BuildHomeHtml(service, rateProvider, message, isError);
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapPost("/rides/create", async (HttpRequest req) =>
{
    var form = await req.ReadFormAsync();
    var passengerId = form["passengerId"].ToString().Trim();
    var rideType = form["rideType"].ToString().Trim();
    if (string.IsNullOrWhiteSpace(rideType))
    {
        rideType = "Standard";
    }

    var pickupLat = ParseDouble(form["pickupLat"].ToString(), 41.0082);
    var pickupLon = ParseDouble(form["pickupLon"].ToString(), 28.9784);
    var dropoffLat = ParseDouble(form["dropoffLat"].ToString(), 41.0422);
    var dropoffLon = ParseDouble(form["dropoffLon"].ToString(), 29.0083);

    try
    {
        var passenger = service.Passengers.FirstOrDefault(p => p.PassengerId == passengerId)
            ?? throw new RideDomainException($"Yolcu bulunamadı: {passengerId}");

        var pickup = new Location("Pickup", pickupLat, pickupLon);
        var dropoff = new Location("Dropoff", dropoffLat, dropoffLon);
        var created = service.CreateRideRequest(passenger, pickup, dropoff, rideType, DateTime.UtcNow);

        return Results.Redirect($"/?msg={Uri.EscapeDataString($"Talep oluşturuldu: {created.RequestId}")}");
    }
    catch (Exception ex)
    {
        return Results.Redirect($"/?msg={Uri.EscapeDataString(ex.Message)}&err=1");
    }
});

app.MapPost("/rides/{id}/assign-nearest", (string id) =>
{
    try
    {
        var driver = service.AssignNearestDriver(id);
        return Results.Redirect($"/?msg={Uri.EscapeDataString($"{id} -> Sürücü {driver.Name} ({driver.DriverId}) atandı.")}");
    }
    catch (Exception ex)
    {
        return Results.Redirect($"/?msg={Uri.EscapeDataString(ex.Message)}&err=1");
    }
});

app.MapPost("/rides/match-pending", () =>
{
    try
    {
        var count = service.OptimizeAndAllocatePendingRides();
        return Results.Redirect($"/?msg={Uri.EscapeDataString($"{count} bekleyen talep eşleştirildi.")}");
    }
    catch (Exception ex)
    {
        return Results.Redirect($"/?msg={Uri.EscapeDataString(ex.Message)}&err=1");
    }
});

app.MapPost("/rides/{id}/complete", async (string id, HttpRequest req) =>
{
    var form = await req.ReadFormAsync();
    var rating = ParseDouble(form["rating"].ToString(), 5.0);

    try
    {
        service.CompleteRide(id, rating);
        return Results.Redirect($"/?msg={Uri.EscapeDataString($"{id} tamamlandı (Puan: {rating:0.0}).")}");
    }
    catch (Exception ex)
    {
        return Results.Redirect($"/?msg={Uri.EscapeDataString(ex.Message)}&err=1");
    }
});

app.MapPost("/rides/{id}/cancel", (string id) =>
{
    try
    {
        service.CancelRide(id);
        return Results.Redirect($"/?msg={Uri.EscapeDataString($"{id} iptal edildi.")}");
    }
    catch (Exception ex)
    {
        return Results.Redirect($"/?msg={Uri.EscapeDataString(ex.Message)}&err=1");
    }
});

app.MapGet("/reports", () =>
{
    var html = BuildReportsHtml(service, rateProvider, dbPath, ratesPath);
    return Results.Content(html, "text/html; charset=utf-8");
});

app.Run();

string ResolveSolutionRoot(string contentRoot)
{
    var dir = new DirectoryInfo(contentRoot);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "RideSharingSolution.sln")))
        {
            return dir.FullName;
        }
        dir = dir.Parent;
    }

    var parent = Directory.GetParent(contentRoot);
    return parent?.FullName ?? contentRoot;
}

void SeedInitialDataIfEmpty(RideService svc)
{
    if (svc.Drivers.Count == 0)
    {
        svc.RegisterDriver(new Driver("DRV-1", "Ahmet Yılmaz", "+90 555 100 01 01", new Vehicle("VEH-1", "Toyota Corolla", "34 ABC 101", 4), new Location("Merkez", 41.0120, 28.9850), 4.9));
        svc.RegisterDriver(new Driver("DRV-2", "Elif Demir", "+90 555 100 02 02", new Vehicle("VEH-2", "Honda Civic", "34 DEF 202", 4), new Location("Beşiktaş", 41.0350, 29.0020), 4.8));
        svc.RegisterDriver(new Driver("DRV-3", "Murat Kaya", "+90 555 100 03 03", new Vehicle("VEH-3", "Mercedes Vito", "34 GHI 303", 7), new Location("Şişli", 41.0600, 29.0200), 4.95));
    }

    if (svc.Passengers.Count == 0)
    {
        svc.RegisterPassenger(new Passenger("PSG-1", "Emre Can", "+90 555 200 01 01", 4.9));
        svc.RegisterPassenger(new Passenger("PSG-2", "Zeynep Arslan", "+90 555 200 02 02", 4.85));
    }
}

double ParseDouble(string raw, double fallback)
{
    if (double.TryParse(raw.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
    {
        return val;
    }
    return fallback;
}

string Enc(string? text) => System.Net.WebUtility.HtmlEncode(text ?? string.Empty);

string BuildHomeHtml(RideService svc, IRateProvider ratesProvider, string message, bool isError)
{
    var rates = ratesProvider.GetRates();
    var passengers = svc.Passengers;
    var drivers = svc.Drivers;
    var rides = svc.Requests;

    var sb = new StringBuilder();
    sb.Append("<!DOCTYPE html><html lang='tr'><head><meta charset='utf-8' /><meta name='viewport' content='width=device-width, initial-scale=1' /><title>RideSharing System</title>");
    sb.Append("<style>body{font-family:Arial,sans-serif;margin:24px;background:#121212;color:#f3f3f3}a{color:#69b7ff;text-decoration:none}nav{margin-bottom:18px;display:flex;gap:16px}.card{background:#1e1e1e;border:1px solid #333;border-radius:8px;padding:16px;margin-bottom:18px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(210px,1fr));gap:12px}label{display:block;font-size:13px;margin-bottom:4px;color:#bbb}input,select{width:100%;padding:8px;border-radius:6px;border:1px solid #444;background:#141414;color:#fff;box-sizing:border-box}button{padding:8px 12px;border-radius:6px;border:0;background:#2b7de9;color:#fff;cursor:pointer;font-weight:600}button.secondary{background:#444}button.danger{background:#c0392b}table{width:100%;border-collapse:collapse;margin-top:10px}th,td{border-bottom:1px solid #2e2e2e;padding:8px;text-align:left;font-size:14px}.msg-ok{background:#1b3b24;border:1px solid #2e7d46;padding:10px 14px;border-radius:6px;margin-bottom:14px}.msg-err{background:#471d1d;border:1px solid #b83b3b;padding:10px 14px;border-radius:6px;margin-bottom:14px}.inline-form{display:inline-flex;gap:6px;align-items:center}.inline-form input[type='number']{width:64px;padding:5px}</style></head><body>");
    sb.Append("<nav><a href='/'><strong>Ana Sayfa</strong></a><a href='/reports'><strong>Raporlar ve Loglar</strong></a></nav>");
    sb.Append($"<p style='color:#aaa;font-size:13px;'>Tarife: <strong>{rates.BaseRatePerKm:0.00}</strong> / km + <strong>{rates.PerMinuteRate:0.00}</strong> / dk ({Enc(rates.SourceInfo)})</p>");

    if (!string.IsNullOrWhiteSpace(message))
    {
        var cls = isError ? "msg-err" : "msg-ok";
        sb.Append($"<div class='{cls}'>{Enc(message)}</div>");
    }

    sb.Append("<div class='card'><h2>Yeni Yolculuk Talebi Oluştur</h2><form method='post' action='/rides/create'><div class='grid'>");
    sb.Append("<div><label>Yolcu</label><select name='passengerId'>");
    foreach (var p in passengers)
    {
        sb.Append($"<option value='{Enc(p.PassengerId)}'>{Enc(p.Name)} ({Enc(p.PassengerId)})</option>");
    }
    sb.Append("</select></div>");

    sb.Append("<div><label>Talep Tipi</label><select name='rideType'><option value='Standard'>Standard</option><option value='VIP'>VIP</option><option value='Shared'>Shared</option></select></div>");
    sb.Append("<div><label>Alış Enlem (Lat)</label><input name='pickupLat' value='41.0082' /></div>");
    sb.Append("<div><label>Alış Boylam (Lon)</label><input name='pickupLon' value='28.9784' /></div>");
    sb.Append("<div><label>Varış Enlem (Lat)</label><input name='dropoffLat' value='41.0422' /></div>");
    sb.Append("<div><label>Varış Boylam (Lon)</label><input name='dropoffLon' value='29.0083' /></div>");
    sb.Append("</div><br/><button type='submit'>Talep Oluştur</button></form></div>");

    sb.Append("<div class='card'><h2>Eşleştirme İşlemleri</h2><form method='post' action='/rides/match-pending' style='display:inline;'><button type='submit'>Bekleyenleri Optimize Eşleştir</button></form></div>");

    sb.Append("<div class='card'><h2>Yolculuklar</h2><table><thead><tr><th>ID</th><th>Tip</th><th>Yolcu</th><th>Sürücü</th><th>Tahmini Ücret</th><th>Durum</th><th>İşlemler</th></tr></thead><tbody>");
    foreach (var r in rides)
    {
        var driverName = r.AssignedDriver is null ? "-" : $"{r.AssignedDriver.Name} ({r.AssignedDriver.DriverId})";
        sb.Append("<tr>");
        sb.Append($"<td>{Enc(r.RequestId)}</td>");
        sb.Append($"<td>{Enc(r.RideCategory)}</td>");
        sb.Append($"<td>{Enc(r.Requester.Name)}</td>");
        sb.Append($"<td>{Enc(driverName)}</td>");
        sb.Append($"<td>{Enc(r.EstimatedFare.ToString())}</td>");
        sb.Append($"<td>{Enc(r.Status.ToString())}</td>");
        sb.Append("<td>");
        sb.Append($"<form class='inline-form' method='post' action='/rides/{Uri.EscapeDataString(r.RequestId)}/assign-nearest'><button type='submit' class='secondary'>En Yakın Sürücü</button></form> ");
        sb.Append($"<form class='inline-form' method='post' action='/rides/{Uri.EscapeDataString(r.RequestId)}/complete'><input type='number' step='0.1' min='1' max='5' name='rating' value='5.0' /><button type='submit'>Tamamla</button></form> ");
        sb.Append($"<form class='inline-form' method='post' action='/rides/{Uri.EscapeDataString(r.RequestId)}/cancel'><button type='submit' class='danger'>İptal</button></form>");
        sb.Append("</td></tr>");
    }
    sb.Append("</tbody></table></div>");

    sb.Append("<div class='card'><h2>Sürücüler</h2><table><thead><tr><th>ID</th><th>Ad</th><th>Araç</th><th>Puan</th><th>Müsaitlik</th></tr></thead><tbody>");
    foreach (var d in drivers)
    {
        sb.Append("<tr>");
        sb.Append($"<td>{Enc(d.DriverId)}</td>");
        sb.Append($"<td>{Enc(d.Name)}</td>");
        sb.Append($"<td>{Enc(d.AssignedVehicle.ToString())}</td>");
        sb.Append($"<td>{d.Rating:0.00}</td>");
        sb.Append($"<td>{(d.IsAvailable ? "Müsait" : "Meşgul")}</td>");
        sb.Append("</tr>");
    }
    sb.Append("</tbody></table></div></body></html>");
    return sb.ToString();
}

string BuildReportsHtml(RideService svc, IRateProvider ratesProvider, string currentDbPath, string currentRatesPath)
{
    _ = ratesProvider.GetRates();
    var totalRevenue = svc.CalculateTotalCompletedRevenueIterative();
    var anomalies = svc.DetectAnomalies();
    var logs = svc.Logs;

    var sb = new StringBuilder();
    sb.Append("<!DOCTYPE html><html lang='tr'><head><meta charset='utf-8' /><meta name='viewport' content='width=device-width, initial-scale=1' /><title>Raporlar ve Loglar</title>");
    sb.Append("<style>body{font-family:Arial,sans-serif;margin:24px;background:#121212;color:#f3f3f3}a{color:#69b7ff;text-decoration:none}nav{margin-bottom:18px;display:flex;gap:16px}.card{background:#1e1e1e;border:1px solid #333;border-radius:8px;padding:16px;margin-bottom:18px}table{width:100%;border-collapse:collapse;margin-top:10px}th,td{border-bottom:1px solid #2e2e2e;padding:8px;text-align:left;font-size:14px}code{color:#9cdcfe}</style></head><body>");
    sb.Append("<nav><a href='/'><strong>Ana Sayfa</strong></a><a href='/reports'><strong>Raporlar ve Loglar</strong></a></nav>");

    sb.Append("<div class='card'><h2>Özet ve Dosya Yolları</h2>");
    sb.Append($"<p>Tamamlanan Yolculuk Toplam Geliri (İteratif): <strong>{Enc(totalRevenue.ToString())}</strong></p>");
    sb.Append($"<p>DB Dosyası: <code>{Enc(currentDbPath)}</code></p>");
    sb.Append($"<p>Tarife Dosyası: <code>{Enc(currentRatesPath)}</code></p></div>");

    sb.Append("<div class='card'><h2>Anomali Uyarıları</h2>");
    if (anomalies.Count == 0)
    {
        sb.Append("<p>Herhangi bir anomali tespit edilmedi.</p>");
    }
    else
    {
        sb.Append("<ul>");
        foreach (var item in anomalies)
        {
            sb.Append($"<li>{Enc(item)}</li>");
        }
        sb.Append("</ul>");
    }
    sb.Append("</div>");

    sb.Append("<div class='card'><h2>İşlem Logları (OperationLog)</h2><table><thead><tr><th>Log</th></tr></thead><tbody>");
    foreach (var log in logs)
    {
        sb.Append($"<tr><td>{Enc(log.ToString())}</td></tr>");
    }
    sb.Append("</tbody></table></div></body></html>");
    return sb.ToString();
}