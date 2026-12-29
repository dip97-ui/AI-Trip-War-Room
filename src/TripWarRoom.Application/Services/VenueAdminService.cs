using System.Globalization;
using TripWarRoom.Application.Abstractions;
using TripWarRoom.Application.Contracts;
using TripWarRoom.Domain.Entities;
using TripWarRoom.Domain.Exceptions;
using TripWarRoom.Domain.Services;

namespace TripWarRoom.Application.Services;

public interface IVenueAdminService
{
    Task<VenueUploadResponse> UploadAsync(VenueUploadRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<string>> DestinationsAsync(CancellationToken ct = default);
}

/// <summary>
/// Admin-facing venue dataset management (PRD 6.3). Every row is validated against the same rules the
/// domain enforces, and a bad row is reported with the reason instead of failing the whole upload.
/// </summary>
public sealed class VenueAdminService(IVenueRepository venues, IUnitOfWork unitOfWork) : IVenueAdminService
{
    public async Task<VenueUploadResponse> UploadAsync(VenueUploadRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Destination))
            throw new ValidationFailedException("A destination name is required.");
        if (request.Venues is null || request.Venues.Count == 0)
            throw new ValidationFailedException("The upload contains no venues.");

        var accepted = new List<Venue>();
        var rejections = new List<VenueUploadRejection>();

        for (var index = 0; index < request.Venues.Count; index++)
        {
            var row = request.Venues[index];
            var errors = new List<string>();

            var open = ParseTime(row.HoursOpen, "opening", errors);
            var close = ParseTime(row.HoursClose, "closing", errors);

            if (row.PricePerPerson <= 0) errors.Add("price per person must be a positive number");
            if (row.Lat is < -90 or > 90) errors.Add("latitude must be between -90 and 90");
            if (row.Lng is < -180 or > 180) errors.Add("longitude must be between -180 and 180");

            foreach (var tag in row.DietaryTags ?? [])
            {
                if (!DietaryTagVocabulary.IsKnown(tag)) errors.Add($"unknown dietary tag '{tag}'");
            }

            if (errors.Count == 0)
            {
                try
                {
                    accepted.Add(new Venue(Guid.NewGuid(), request.Destination, row.Name, row.Category,
                        row.PricePerPerson, row.DietaryTags ?? [], open!.Value, close!.Value, row.Lat, row.Lng,
                        row.Description ?? string.Empty, row.Rating ?? 4.0));
                }
                catch (DomainException ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (errors.Count > 0)
            {
                rejections.Add(new VenueUploadRejection(index, row.Name ?? string.Empty, errors));
            }
        }

        if (accepted.Count > 0)
        {
            if (request.ReplaceExisting) await venues.RemoveByDestinationAsync(request.Destination, ct);
            await venues.AddRangeAsync(accepted, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new VenueUploadResponse(request.Destination, request.Venues.Count, accepted.Count, rejections);
    }

    public Task<IReadOnlyList<string>> DestinationsAsync(CancellationToken ct = default) => venues.ListDestinationsAsync(ct);

    private static TimeOnly? ParseTime(string? value, string label, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"a {label} time is required");
            return null;
        }

        if (TimeOnly.TryParseExact(value, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        errors.Add($"the {label} time '{value}' is not a valid 24-hour HH:mm time");
        return null;
    }
}
