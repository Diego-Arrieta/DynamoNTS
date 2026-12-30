using System;
using DynamoGIS.Data;
using DynamoGIS.Geometry;
using DynamoGIS.Tests.Helpers;
using System.Collections.Generic;
using Xunit;

namespace DynamoGIS.Tests.Data
{
    public class NtsFeatureTests
    {
        private static NtsSchema SchemaWith(params string[] names)
        {
            var fields = new List<NtsField>();
            foreach (var name in names)
            {
                fields.Add(NtsField.ByNameAndType(name, name == "N" ? NtsFieldType.Integer : NtsFieldType.String));
            }

            return NtsSchema.ByFields(fields);
        }

        #region Factories

        [Fact]
        public void Create_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => NtsFeature.ByGeometryAndSchema(null!, SchemaWith("Name")));
        }

        [Fact]
        public void Create_NullSchema_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(
                () => NtsFeature.ByGeometryAndSchema(TestGeometries.Point(0, 0), null!));
        }

        [Fact]
        public void Create_FromSchema_StartsWithAllNullValues()
        {
            var feature = NtsFeature.ByGeometryAndSchema(TestGeometries.Point(0, 0), SchemaWith("Name", "N"));

            Assert.Equal(2, feature.Record.Count);
            Assert.All(feature.Record.Values, v => Assert.Null(v));
        }

        [Fact]
        public void ByRecord_ClonesTheInputRecord()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute>
            {
                NtsAttribute.ByNameAndValue("Name", "A")
            });

            var feature = NtsFeature.ByRecord(TestGeometries.Point(0, 0), record);
            var mutated = feature.WithValueByName("Name", "B");

            Assert.Equal("B", mutated.GetValue("Name"));
            Assert.Equal("A", record.GetValue("Name"));
        }

        [Fact]
        public void ByAttributes_NullList_ProducesEmptyRecord()
        {
            var feature = NtsFeature.ByAttributes(TestGeometries.Point(0, 0), null!);

            Assert.Equal(0, feature.Record.Count);
        }

        [Fact]
        public void ByAttributes_MapsAttributeValues()
        {
            var attributes = new List<NtsAttribute>
            {
                NtsAttribute.ByNameAndValue("Name", "A"),
                NtsAttribute.ByNameAndValue("N", 10)
            };

            var feature = NtsFeature.ByAttributes(TestGeometries.Point(0, 0), attributes);

            Assert.Equal(2, feature.Record.Count);
            Assert.Equal("A", feature.GetValue("Name"));
        }

        [Fact]
        public void ByDictionary_NullProperties_ProducesEmptyRecord()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), null!);

            Assert.Equal(0, feature.Record.Count);
        }

        [Fact]
        public void ByDictionary_MapsPropertyValues()
        {
            var properties = new Dictionary<string, object?>
            {
                ["Name"] = "A",
                ["N"] = 10
            };

            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), properties);

            Assert.Equal(2, feature.Record.Count);
            Assert.Equal("A", feature.GetValue("Name"));
            Assert.Equal(10, feature.GetValue("N"));
        }

        #endregion

        #region Property delegates

        [Fact]
        public void Geometry_ExposesTheUnderlyingGeometry()
        {
            var point = TestGeometries.Point(3, 4);
            var feature = NtsFeature.ByDictionary(point, new Dictionary<string, object?>());

            Assert.Same(point, feature.Geometry);
        }

        [Fact]
        public void Schema_MatchesRecordSchema()
        {
            var feature = NtsFeature.ByGeometryAndSchema(TestGeometries.Point(0, 0), SchemaWith("Name"));

            Assert.Same(feature.Record.Schema, feature.Schema);
        }

        [Fact]
        public void GetValue_IsCaseInsensitive()
        {
            var properties = new Dictionary<string, object?> { ["Name"] = "A" };
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), properties);

            Assert.Equal("A", feature.GetValueByName("name"));
        }

        [Fact]
        public void GetValue_UnknownField_ReturnsNull()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), new Dictionary<string, object?>());

            Assert.Null(feature.GetValueByName("Missing"));
        }

        #endregion

        #region Mutation helpers

        [Fact]
        public void WithAttribute_Null_ThrowsArgumentNullException()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), new Dictionary<string, object?>());

            Assert.Throws<ArgumentNullException>(() => feature.WithAttribute(null!));
        }

        [Fact]
        public void WithAttribute_ReturnsNewFeatureAndLeavesOriginalUnchanged()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0),
                new Dictionary<string, object?> { ["Name"] = "A" });
            var attribute = NtsAttribute.ByNameAndValue("Name", "B");

            var updated = feature.WithAttribute(attribute);

            Assert.Equal("B", updated.GetValue("Name"));
            Assert.Equal("A", feature.GetValue("Name"));
            Assert.NotSame(feature, updated);
        }

        [Fact]
        public void WithValue_AddsMissingFieldToSchema()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0),
                new Dictionary<string, object?> { ["Name"] = "A" });

            var updated = feature.WithValueByName("Extra", 7);

            Assert.Equal(2, updated.Record.Count);
            Assert.NotNull(updated.Schema.FieldByName("Extra"));
        }

        [Fact]
        public void WithValue_UnsupportedIdentifier_ThrowsArgumentException()
        {
            var feature = NtsFeature.ByDictionary(TestGeometries.Point(0, 0), new Dictionary<string, object?>());

            Assert.Throws<ArgumentException>(() => feature.WithValue(123, "x"));
        }

        #endregion

        #region ToString

        [Fact]
        public void ToString_ShowsGeometryTypeAndAttributeCount()
        {
            var properties = new Dictionary<string, object?>
            {
                ["Name"] = "A",
                ["N"] = 10
            };

            var feature = TestGeometries.Feature(TestGeometries.Point(0, 0), properties);

            Assert.Equal("NtsFeature(Geom=Point, Attrs=2)", feature.ToString());
        }

        #endregion
    }
}
