using System.Text.Json;
using FluentAssertions;
using SRM.Api.Utils;
using SRM.Api.Utils.Extensions;

namespace SRM.UnitTests;

public class DateHandlingTests
{
    [Theory]
    [InlineData(2024, 2, 29)]
    [InlineData(2026, 12, 31)]
    [InlineData(2027, 1, 1)]
    [InlineData(2000, 2, 29)]
    [InlineData(1900, 1, 1)]
    public void DateOnly_Construction_AcceptsValidCalendarDates(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);

        date.Year.Should().Be(year);
        date.Month.Should().Be(month);
        date.Day.Should().Be(day);
    }

    [Theory]
    [InlineData(2023, 2, 29)]
    [InlineData(1900, 2, 29)]
    [InlineData(2024, 4, 31)]
    [InlineData(2024, 13, 1)]
    [InlineData(2024, 0, 1)]
    [InlineData(2024, 1, 0)]
    public void DateOnly_Construction_RejectsInvalidCalendarDates(int year, int month, int day)
    {
        var action = () => new DateOnly(year, month, day);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(2024, 2, 28, 2024, 2, 29)]
    [InlineData(2024, 2, 29, 2024, 3, 1)]
    [InlineData(2023, 12, 31, 2024, 1, 1)]
    [InlineData(2024, 1, 31, 2024, 2, 1)]
    [InlineData(2024, 3, 1, 2024, 2, 29)]
    public void DateOnly_AddDays_HandlesMonthYearAndLeapBoundaries(
        int startYear, int startMonth, int startDay,
        int endYear, int endMonth, int endDay)
    {
        var start = new DateOnly(startYear, startMonth, startDay);
        var expected = new DateOnly(endYear, endMonth, endDay);

        var result = start < expected
            ? start.AddDays(expected.DayNumber - start.DayNumber)
            : start.AddDays(expected.DayNumber - start.DayNumber);

        result.Should().Be(expected);
    }

    [Fact]
    public void ToUtcDate_PreservesCalendarDateAndUsesUtcMidnight()
    {
        var input = new DateTime(2024, 2, 29, 23, 59, 59, 987, DateTimeKind.Local);

        var result = input.ToUtcDate();

        result.Should().Be(new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Utc));
        result.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Theory]
    [InlineData("2024-02-29T23:59:59Z", 2024, 2, 29)]
    [InlineData("2024-02-29T23:30:00-03:00", 2024, 3, 1)]
    [InlineData("2024-01-01T00:15:00+14:00", 2023, 12, 31)]
    [InlineData("2024-12-31T23:59:59.9999999Z", 2024, 12, 31)]
    public void UtcDateJsonConverter_Read_NormalizesInstantToUtcDate(
        string jsonDate, int year, int month, int day)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new UtcDateJsonConverter());

        var result = JsonSerializer.Deserialize<DateTime>(JsonSerializer.Serialize(jsonDate), options);

        result.Should().Be(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc));
        result.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Theory]
    [InlineData("\"not-a-date\"")]
    [InlineData("123")]
    [InlineData("null")]
    [InlineData("\"2024-02-30T00:00:00Z\"")]
    public void UtcDateJsonConverter_Read_RejectsInvalidJsonDates(string json)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new UtcDateJsonConverter());

        var action = () => JsonSerializer.Deserialize<DateTime>(json, options);

        action.Should().Throw<JsonException>();
    }

    [Fact]
    public void ArgentinaDate_Today_IsConsistentWithRelativePredicates()
    {
        var today = ArgentinaDate.Today();

        ArgentinaDate.IsPast(today.AddDays(-1)).Should().BeTrue();
        ArgentinaDate.IsPast(today).Should().BeFalse();
        ArgentinaDate.IsTodayOrAfter(today).Should().BeTrue();
        ArgentinaDate.IsTodayOrAfter(today.AddDays(1)).Should().BeTrue();
        ArgentinaDate.IsTodayOrAfter(today.AddDays(-1)).Should().BeFalse();
    }

    [Theory]
    [InlineData(-365)]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(365)]
    public void IsWithin24HoursOfCheckIn_DoesNotMatchPastOrDistantFutureDates(int dayOffset)
    {
        var date = ArgentinaDate.Today().AddDays(dayOffset);

        ArgentinaDate.IsWithin24HoursOfCheckIn(date).Should().BeFalse();
    }

    [Fact]
    public void DateOnly_DayNumber_DifferenceMatchesStayNightCount()
    {
        var checkIn = new DateOnly(2024, 2, 28);
        var checkOut = new DateOnly(2024, 3, 2);

        (checkOut.DayNumber - checkIn.DayNumber).Should().Be(3);
    }
}
