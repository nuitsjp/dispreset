using System;

namespace DisPreset.Domain.Notes;

public sealed record Note(Guid Id, string Title, string Body, int Version, DateTime UpdatedAt);
