using System.Text.Json;
using System.Text.Json.Serialization;

namespace DealershipTycoon.Sim.Save;

public sealed class SaveLoadException : Exception
{
    public SaveLoadException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Turns <see cref="SaveData"/> into JSON text and back. File access is the caller's job.</summary>
public static class SaveSerializer
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string Serialize(SaveData save) => JsonSerializer.Serialize(save, Options);

    public static SaveData Deserialize(string json)
    {
        SaveData? save;
        try
        {
            // Read the header first so a save from a newer game gives a clear message rather than a parse error.
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("format", out var format)
                    || format.ValueKind != JsonValueKind.String
                    || format.GetString() != SaveData.FormatId)
                {
                    throw new SaveLoadException("This file is not a Dealership Tycoon save.");
                }

                if (!root.TryGetProperty("version", out var versionElement) || versionElement.ValueKind != JsonValueKind.Number
                    || !versionElement.TryGetInt32(out int version))
                {
                    throw new SaveLoadException("The save has no version number.");
                }

                if (version > SaveData.CurrentVersion)
                {
                    throw new SaveLoadException(
                        $"The save is from a newer version of the game (save format {version}, this game reads up to {SaveData.CurrentVersion}).");
                }

                if (version < SaveData.OldestSupportedVersion)
                {
                    throw new SaveLoadException(
                        $"The save is from an older prototype build (save format {version}) and can't be loaded by this one.");
                }

                // v52 -> v53: missing AutoBuyPrivateCars defaults to true for existing careers.
                // v51 -> v52: recon plan items record whether the player manually overrode their repair method; older saves default to false.
                // v50 -> v51: auction lots record which house listed them; older saves load as Local.
                // v49 -> v50: a missing staff discount limit uses the content default.
                // v48 -> v49: existing dealer policies keep zero used cars in reserve unless the player sets a minimum.
                // v47 -> v48: missing repair advantage checks default to disabled and zero.
                // v46 -> v47: old saves start with no recorded kit usage.
                // v45 -> v46: parts replenishment defaults to off with no targets.
                // v44 -> v45: automatic dealer sales are off in existing careers.
                // v43 -> v44: batch buying criteria start disabled in older careers.
                // v42 -> v43: jobs without an assigned mechanic remain open to the whole shop.
                // v41 -> v42: missing markdown rules load disabled, leaving all stickers unchanged.
                // v33 -> v34: persistent PeopleRegistry (ages, occupations, incomes, credit, ownership history) & car TitleHistory.
                // v32 -> v33: business credit score, fixed-term bank loans, and numeric customer credit scores.
                // v31 -> v32: real owned tow truck vehicle (`IsServiceVehicle`, `ServiceRole`) stored as a Car.
                // v30 -> v31: staff gain 0-100 sub-skills, experience years, resume estimates, interview state,
                // skill growth progress, and repair/move counters. Older saves derive 0-100 sub-skills from Skill.
                // v29 -> v30: new trade-ins use the arrival standard. Earlier saves retain existing held cars.
                // v28 -> v29: ongoing legacy repair visits default to zero recorded findings and repairs.
                // v27 -> v28: shopper departure summaries start empty on earlier saves.
                // v26 -> v27: new auction acquisitions carry a per-car fee. Older fees stay in the ledger.
                // v25 -> v26: no saved manufacturer agreement means the store starts independent.
                // v24 -> v25: Buy Here Pay Here arrived: lending is off and there are no loans.
                // v23 -> v24: market segments became six buyer demographics; SaveMapper drops the old histories and
                // starts the new ones at normal.
                // v21 -> v22: no car is recorded as already cleaned.
                // v20 -> v21: the arrival standard defaults to "fair or better"; no car already in stock is held by it.
                // v19 -> v20: cars gained HeldOffSale (false), and spaces may be Off sale.
                // v18 -> v19: older cars don't record their value when priced, so a repair leaves their price alone.
                // v22 -> v23: cars remember their shop visits; SaveMapper reads older ones from ReconInspected.
                // v17 -> v18: queued repairs with no saved step start that step from the beginning.
                // v16 -> v17: missing Naming defaults to Legacy so older names and auction records match.
                // v15 -> v16: parts gained CheckedHealth (an inspection's reading); older parts have none.
                // v14 -> v15: cars disclose known problems, no complaints, no suspension.
                // v13 -> v14: cars load As Is, no recent sales can come back, store policy defaults (As Is, $250 goodwill).
                // v12 -> v13: no goal list means an older career: every first-week goal loads done.
                // v11 -> v12: no unlock list means an older career: everything loads unlocked.
                // v10 -> v11: existing cars default to used; new-stock identity is now saved.
                // v9 -> v10: the durable world history defaults to empty. Existing catalog/ledger history is still available.
                // v8 -> v9: rival records default to empty; old disposals have no model id.
                // Versions between OldestSupportedVersion and CurrentVersion are migrated here, one step at a time.
                // v34 -> v35: missing store APR keeps the old finance charge; old contracts retain their recorded payments.
                // v7 -> v8: cars gained AuctionReserve, ArbitrationUntilDay and AnnouncedAtSale; their defaults
                // (no reserve, not eligible, nothing announced) are right for v7 saves, so no rewrite is needed.
            }

            save = JsonSerializer.Deserialize<SaveData>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new SaveLoadException($"The save file is damaged: {ex.Message}", ex);
        }

        return save ?? throw new SaveLoadException("The save file is empty.");
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
