namespace TripWarRoom.Application.Contracts;

public sealed record VenueUploadItem(
    string Name,
    string Category,
    decimal PricePerPerson,
    IReadOnlyList<string>? DietaryTags,
    string HoursOpen,
    string HoursClose,
    double Lat,
    double Lng,
    string? Description,
    double? Rating);

public sealed record VenueUploadRequest(string Destination, bool ReplaceExisting, IReadOnlyList<VenueUploadItem> Venues);

public sealed record VenueUploadResponse(string Destination, int Accepted, int Imported, IReadOnlyList<VenueUploadRejection> Rejected);

public sealed record VenueUploadRejection(int Index, string Name, IReadOnlyList<string> Errors);
