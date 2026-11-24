using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>Makes plausible used cars for the scenario year: model by popularity, age, miles, wear and hidden defects.</summary>
public static class CarFactory
{
    public static Car Create(ContentDatabase content, SimRandom rng, int id, int currentYear)
    {
        var models = content.CarModels.Where(m => m.FirstYear <= currentYear).ToList();
        var model = PickWeighted(rng, models, m => 0.3 + m.Popularity);

        int oldest = Math.Max(model.FirstYear, currentYear - 10);
        // Used stock is rarely this year's model, unless the model is brand new.
        int newest = Math.Min(model.LastYear, model.FirstYear <= currentYear - 1 ? currentYear - 1 : currentYear);

        // Most used stock is 2 to 6 years old.
        int age = Math.Clamp((int)Math.Round(Normal(rng, 4, 2)), currentYear - newest, currentYear - oldest);
        int year = currentYear - age;

        double milesPerYear = Math.Max(4000, Normal(rng, content.Balance.Market.MilesPerYear, 3500));
        int mileage = (int)Math.Round(Math.Max(1500, milesPerYear * Math.Max(0.4, age + rng.NextDouble() * 0.8 - 0.4)) / 100) * 100;

        int condition = (int)Math.Round(Math.Clamp(90 - age * 3.5 - mileage / 10_000.0 * 2 + Normal(rng, 0, 9), 12, 98));

        var paint = PickWeighted(rng, content.PaintColors.ToList(), p => p.Popularity);

        // Older, higher-mileage, less reliable cars hide more problems.
        double expected = (1 - model.Reliability) * (0.4 + age / 3.0 + mileage / 50_000.0);
        int defectCount = Math.Min(4, Poisson(rng, expected));
        var defectIds = content.Defects.Select(d => d.Id).ToList();
        var defects = new List<CarDefect>();
        for (int i = 0; i < defectCount && defectIds.Count > 0; i++)
        {
            int pick = rng.NextInt(defectIds.Count);
            defects.Add(new CarDefect(defectIds[pick], known: false));
            defectIds.RemoveAt(pick);
        }

        return new Car(id, model.Id, year, mileage, condition, paint.Id, defects);
    }

    internal static T PickWeighted<T>(SimRandom rng, IReadOnlyList<T> items, Func<T, double> weight)
    {
        double total = items.Sum(weight);
        double roll = rng.NextDouble() * total;
        foreach (var item in items)
        {
            roll -= weight(item);
            if (roll < 0)
            {
                return item;
            }
        }

        return items[^1];
    }

    internal static double Normal(SimRandom rng, double mean, double stdDev)
    {
        // Box-Muller.
        double u1 = 1.0 - rng.NextDouble();
        double u2 = rng.NextDouble();
        return mean + stdDev * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    internal static int Poisson(SimRandom rng, double lambda)
    {
        double limit = Math.Exp(-lambda);
        double product = rng.NextDouble();
        int count = 0;
        while (product > limit && count < 20)
        {
            count++;
            product *= rng.NextDouble();
        }

        return count;
    }
}
