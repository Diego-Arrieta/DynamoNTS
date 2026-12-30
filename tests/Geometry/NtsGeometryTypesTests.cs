using DynamoGIS.Geometry;
using System;
using Xunit;

namespace DynamoGIS.Tests.Geometry
{
    public class NtsGeometryTypesTests
    {
        [Theory]
        [InlineData("None", NtsGeometryType.None)]
        [InlineData("Point", NtsGeometryType.Point)]
        [InlineData("LineString", NtsGeometryType.LineString)]
        [InlineData("Polygon", NtsGeometryType.Polygon)]
        [InlineData("MultiPoint", NtsGeometryType.MultiPoint)]
        [InlineData("MultiLineString", NtsGeometryType.MultiLineString)]
        [InlineData("MultiPolygon", NtsGeometryType.MultiPolygon)]
        [InlineData("Mixed", NtsGeometryType.Mixed)]
        public void Parse_AllDefinedMembers_ReturnsExpectedEnumValue(string name, NtsGeometryType expected)
        {
            var actual = NtsGeometryTypes.Parse(name);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void DeclarationOrder_StartsWithNoneAndMatchesExpectedMembers()
        {
            var expected = new[]
            {
                "None",
                "Point",
                "LineString",
                "Polygon",
                "MultiPoint",
                "MultiLineString",
                "MultiPolygon",
                "Mixed"
            };

            Assert.Equal(expected, Enum.GetNames(typeof(NtsGeometryType)));
        }

        [Theory]
        [InlineData("point")]
        [InlineData("POINT")]
        [InlineData("linestring")]
        [InlineData("polygon")]
        [InlineData("mixed")]
        public void Parse_CaseMismatch_ThrowsArgumentExceptionWithValidValues(string name)
        {
            var ex = Assert.Throws<ArgumentException>(() => NtsGeometryTypes.Parse(name));

            AssertContainsValidValues(ex.Message);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Parse_NullOrWhitespace_ThrowsArgumentException(string? name)
        {
            Assert.Throws<ArgumentException>(() => NtsGeometryTypes.Parse(name!));
        }

        [Theory]
        [InlineData("Triangle")]
        [InlineData("0")]
        [InlineData("1")]
        [InlineData("999")]
        [InlineData(" Point ")]
        [InlineData("Point, Polygon")]
        public void Parse_InvalidOrNumericStrings_ThrowsArgumentExceptionWithValidValues(string name)
        {
            var ex = Assert.Throws<ArgumentException>(() => NtsGeometryTypes.Parse(name));

            AssertContainsValidValues(ex.Message);
        }

        private static void AssertContainsValidValues(string message)
        {
            foreach (var member in Enum.GetNames(typeof(NtsGeometryType)))
            {
                Assert.Contains(member, message);
            }
        }
    }
}
