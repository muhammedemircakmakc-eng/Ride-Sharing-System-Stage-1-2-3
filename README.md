# Ride Sharing System (Stage 1, 2 & 3)

Çok katmanlı (.NET 9) araç paylaşımı ve sürücü atama sistemi.

## Mimari ve Katmanlar
- **Domain** (`RideSharing.domain`): Varlıklar (`Driver`, `Passenger`, `Vehicle`, `RideRequest`), değer nesneleri (`Location`, `Money`), arayüzler ve istisnalar.
- **Application** (`RideSharing.Application`): `RideService` (talep oluşturma, en yakın sürücü atama, bekleyenleri optimize eşleştirme, tamamlama/iptal, gelir ve anomali analizi).
- **Infrastructure** (`RideSharing.Infrastructure`): `JsonFileRateProvider` ve `JsonRideRepository` ile JSON tabanlı tarife ve kalıcılık katmanı.
- **WebApp** (`RideSharing.WebApp`): Minimal API / HTML arayüzü (`http://localhost:5137`, `/reports` raporu).
- **Tests** (`RideSharing.Tests`): xUnit birim ve entegrasyon testleri.

## Aşamalar
- **Stage 1:** Temel OOP mimarisi, varlıklar ve `RideService` çekirdek akışı.
- **Stage 2:** Eşleştirme optimizasyonu, durum geçişleri ve JSON kalıcılık/tarife entegrasyonu.
- **Stage 3:** Web arayüzü entegrasyonu, rapor/log ekranı ve uçtan uca doğrulama.

## Çalıştırma ve Test
```bash
dotnet test RideSharingSolution.sln
dotnet run --project RideSharing.WebApp
