using DynamoNTS.Data;
using DynamoNTS.Geometry;
using DynamoNTS.Tests.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace DynamoNTS.Tests.Data
{
    [Collection("WarningCapture")]
    public class NtsLayerOperationsTests
    {
        private static NtsLayer SampleLayer()
        {
            var headers = new[] { "X", "Y", "Name", "Score", "When" };
            var rows = new object?[][]
            {
                new object?[] { 0, 0, "Alpha", 10, new DateTime(2025, 1, 1) },
                new object?[] { 1, 1, "Beta", 20, new DateTime(2025, 6, 1) },
                new object?[] { 2, 2, "alphabet", 30, new DateTime(2025, 12, 1) },
                new object?[] { 3, 3, null, null, null }
            };
            return NtsLayer.ByTable(headers, rows, "Sample");
        }

        #region ByDynamo / ToDynamo

        [Fact]
        public void ByDynamo_NullOrEmpty_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => NtsLayer.ByDynamo(null!));
            Assert.Throws<ArgumentException>(() => NtsLayer.ByDynamo(new List<object?>()));
        }

        [Fact]
        public void ByDynamo_OnlyUnsupportedItems_WarnsAndThrowsArgumentException()
        {
            using var warnings = new WarningCapture();

            Assert.Throws<ArgumentException>(() => NtsLayer.ByDynamo(new object?[] { null, "bad" }));
            Assert.NotEmpty(warnings.Messages);
        }

        [Fact]
        public void ByDynamo_MismatchedDictionaryLength_WarnsAndThrowsWhenNoValidGeometry()
        {
            using var warnings = new WarningCapture();
            var dicts = new List<IDictionary<string, object?>>
            {
                new Dictionary<string, object?> { ["A"] = 1 },
                new Dictionary<string, object?> { ["A"] = 2 }
            };

            Assert.Throws<ArgumentException>(() => NtsLayer.ByDynamo(new object?[] { "bad" }, dicts));
            Assert.Contains(warnings.Messages, m => m.Contains("1 extra item"));
        }

        [Fact]
        public void ToDynamo_EmptyLayer_ReturnsEmptyListsAndWarns()
        {
            using var warnings = new WarningCapture();
            var empty = NtsLayer.CreateEmpty("Empty", NtsSchema.Empty());

            var result = empty.ToDynamo();

            Assert.Empty((List<object>)result["geometries"]);
            Assert.Empty((List<Dictionary<string, object?>>)result["dictionaries"]);
            Assert.Single(warnings.Messages);
        }

        #endregion

        #region Where

        [Fact]
        public void Where_ComparisonOperators_HandleNumbersDatesAndNulls()
        {
            var layer = SampleLayer();

            Assert.Equal(2, layer.Where("Score", NtsFilterOperator.GreaterThan, 10).Count);
            Assert.Equal(3, layer.Where("Score", NtsFilterOperator.GreaterOrEqual, 10).Count);
            Assert.Equal(1, layer.Where("Score", NtsFilterOperator.LessThan, 20).Count);
            Assert.Equal(2, layer.Where("Score", NtsFilterOperator.LessOrEqual, 20).Count);
            Assert.Equal(3, layer.Where("Score", NtsFilterOperator.NotEqual, 10).Count);
            Assert.Equal(1, layer.Where("Score", NtsFilterOperator.IsNull).Count);
            Assert.Equal(2, layer.Where("When", NtsFilterOperator.GreaterOrEqual, new DateTime(2025, 6, 1)).Count);
            Assert.Equal(2, layer.Where("Score", NtsFilterOperator.Between, new[] { 10, 20 }).Count);
            Assert.Equal(2, layer.Where("Score", NtsFilterOperator.In, new[] { 10, 30 }).Count);
        }

        [Fact]
        public void Where_ContainsAndStartsWith_WorkCaseInsensitiveAndCoerceNonText()
        {
            var layer = SampleLayer();

            Assert.Equal(2, layer.Where("Name", NtsFilterOperator.Contains, "PHA").Count);
            Assert.Equal(2, layer.Where("Name", NtsFilterOperator.StartsWith, "alp").Count);
            Assert.Equal(1, layer.Where("Score", NtsFilterOperator.StartsWith, "2").Count);
            Assert.Equal(3, layer.Where("Score", NtsFilterOperator.Contains, "0").Count);
        }

        [Fact]
        public void Where_MissingField_ThrowsListingAvailableColumns()
        {
            var layer = SampleLayer();

            var ex = Assert.Throws<ArgumentException>(() => layer.Where("Missing"));

            Assert.Contains("Score", ex.Message);
            Assert.Contains("Name", ex.Message);
        }

        [Fact]
        public void Where_InvalidOperatorInputs_ThrowArgumentException()
        {
            var layer = SampleLayer();

            Assert.Throws<ArgumentException>(() => layer.Where("Score", NtsFilterOperator.In, "10"));
            Assert.Throws<ArgumentException>(() => layer.Where("Score", NtsFilterOperator.Between, new[] { 30, 10 }));
            Assert.Throws<ArgumentException>(() => layer.Where("Score", NtsFilterOperator.Between, new[] { 10 }));
            Assert.Throws<ArgumentException>(() => layer.Where("Name", NtsFilterOperator.Contains, 123));
        }

        [Fact]
        public void Where_NoMatches_ReturnsEmptyLayerWithWhereSuffix()
        {
            var layer = SampleLayer();

            var result = layer.Where("Score", NtsFilterOperator.GreaterThan, 999);

            Assert.Equal("Sample_Where", result.Name);
            Assert.Equal(0, result.Count);
        }

        #endregion

        #region Column operations

        [Fact]
        public void AddField_AppendsNullColumnWithoutMutatingSource()
        {
            var layer = SampleLayer();

            var updated = layer.AddField("Notes", NtsFieldType.String, 80);

            Assert.Null(layer.Schema.FieldByName("Notes"));
            Assert.NotNull(updated.Schema.FieldByName("Notes"));
            Assert.Equal(80, updated.Schema.FieldByName("Notes")!.Length);
            Assert.All(updated.GetColumnValues("Notes"), Assert.Null);
        }

        [Fact]
        public void WithColumn_CreatesReplacesAndWarnsOnLengthMismatch()
        {
            var layer = SampleLayer();

            using (var wShort = new WarningCapture())
            {
                var shorter = layer.WithColumn("Tag", new object?[] { "a", "b" });
                Assert.Equal(new object?[] { "a", "b", null, null }, shorter.GetColumnValues("Tag"));
                Assert.Single(wShort.Messages);
            }

            using (var wLong = new WarningCapture())
            {
                var longer = layer.WithColumn("Score", new object?[] { 1.5, 2, 3, 4, 5 });
                Assert.Equal(NtsFieldType.Double, longer.Schema.FieldByName("Score")!.Type);
                Assert.Equal(1.5, longer.GetColumnValues("Score")[0]);
                Assert.Single(wLong.Messages);
            }
        }

        [Fact]
        public void RenameColumn_PreservesPositionTypeAndValues()
        {
            var layer = SampleLayer();
            int oldIdx = layer.Schema.FieldNames.IndexOf("Score");

            var renamed = layer.RenameColumn("score", "Points");

            Assert.Equal(oldIdx, renamed.Schema.FieldNames.IndexOf("Points"));
            Assert.Equal(NtsFieldType.Integer, renamed.Schema.FieldByName("Points")!.Type);
            Assert.Equal(new object?[] { 10, 20, 30, null }, renamed.GetColumnValues("Points"));
            Assert.Throws<ArgumentException>(() => layer.RenameColumn("Missing", "X"));
            Assert.Throws<ArgumentException>(() => layer.RenameColumn("Score", "name"));
        }

        [Fact]
        public void RemoveColumns_RemovesKnownWarnsUnknownAndAllowsEmptySchema()
        {
            using var warnings = new WarningCapture();
            var layer = SampleLayer();

            var pruned = layer.RemoveColumns(new[] { "Score", "Ghost" });

            Assert.Null(pruned.Schema.FieldByName("Score"));
            Assert.Single(warnings.Messages);

            var bare = pruned.RemoveColumns(pruned.Schema.FieldNames);
            Assert.Equal(0, bare.Schema.FieldCount);
            Assert.Equal(layer.Count, bare.Count);
        }

        [Fact]
        public void SortBy_PlacesNullsLastIsStableAndInvariant()
        {
            var layer = SampleLayer();

            var asc = layer.SortBy("Score", ascending: true);
            Assert.Equal(new object?[] { 10, 20, 30, null }, asc.GetColumnValues("Score"));

            var desc = layer.SortBy("Score", ascending: false);
            Assert.Equal(new object?[] { 30, 20, 10, null }, desc.GetColumnValues("Score"));

            var byName = layer.SortBy("Name", ascending: true);
            Assert.Equal(new object?[] { "Alpha", "alphabet", "Beta", null }, byName.GetColumnValues("Name"));

            Assert.Throws<ArgumentException>(() => layer.SortBy("Missing"));
        }

        #endregion

        #region ToTable / ByTable

        [Fact]
        public void ToTable_AndByTable_RoundTripPreservingDateTimeAndCoordinates()
        {
            var layer = SampleLayer();
            var table = layer.ToTable();

            var headers = Assert.IsType<List<string>>(table["headers"]);
            var rows = Assert.IsType<List<List<object?>>>(table["rows"]);

            Assert.Equal(new[] { "X", "Y", "Name", "Score", "When" }, headers);
            Assert.Equal(4, rows.Count);
            Assert.IsType<DateTime>(rows[0][4]);

            var rebuilt = NtsLayer.ByTable(headers, rows, "Rebuilt");
            Assert.Equal(4, rebuilt.Count);
            Assert.Equal(new DateTime(2025, 1, 1), rebuilt.Features[0].GetValue("When"));
        }

        [Fact]
        public void ByTable_HandlesZFallbackInvalidRowsAndRowLengthMismatch()
        {
            using var warnings = new WarningCapture();
            var headers = new[] { "X", "Y", "Z", "Tag" };
            var rows = new object?[][]
            {
                new object?[] { "1.5", 2, 3.5, "ok" },
                new object?[] { 4, 5, null },
                new object?[] { 6, 7, 8, "extra-row", "ignored" },
                new object?[] { "bad", 9, 10, "skip" }
            };

            var layer = NtsLayer.ByTable(headers, rows, "Pts", zColumn: "Z");

            Assert.Equal(3, layer.Count);
            Assert.True(layer.Geometries[0].HasZ);
            Assert.False(layer.Geometries[1].HasZ);
            Assert.Null(layer.Features[1].GetValue("Tag"));
            Assert.Equal(4, warnings.Messages.Count);
        }

        [Fact]
        public void ByTable_MissingCoordinateColumns_ThrowsListingAvailableHeaders()
        {
            var ex = Assert.Throws<ArgumentException>(() =>
                NtsLayer.ByTable(new[] { "Lon", "Lat" }, new[] { new object?[] { 1, 2 } }));

            Assert.Contains("Lon", ex.Message);
            Assert.Contains("Lat", ex.Message);
        }

        #endregion
    }
}
