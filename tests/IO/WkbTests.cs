using DynamoGIS.Geometry;
using DynamoGIS.IO;
using DynamoGIS.Projections;
using System;
using Xunit;
using static DynamoGIS.Tests.Helpers.TestGeometries;

namespace DynamoGIS.Tests.IO
{
    public class WkbTests
    {
        // POINT (1 2), little-endian, no SRID.
        private const string Point12Hex =
            "0101000000000000000000F03F0000000000000040";

        #region ToHex / ToBytes

        [Fact]
        public void ToHex_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => WKB.ToHex(null!));
        }

        [Fact]
        public void ToBytes_NullGeometry_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => WKB.ToBytes(null!));
        }

        [Fact]
        public void ToHex_Point2D_ProducesUppercaseLittleEndianWkb()
        {
            var hex = WKB.ToHex(Point(1, 2));

            Assert.Equal(Point12Hex, hex);
        }

        [Fact]
        public void ToBytes_Point2D_HasStandardTwentyOneByteLength()
        {
            var bytes = WKB.ToBytes(Point(1, 2));

            Assert.Equal(21, bytes.Length);
        }

        [Fact]
        public void ToBytes_GeometryWithSrid_IncludesSridBlock()
        {
            var stamped = WKB.FromHex("SRID=4326;" + Point12Hex);

            Assert.Equal(50, WKB.ToHex(stamped!).Length);
        }

        #endregion

        #region FromHex

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void FromHex_BlankInput_ThrowsArgumentException(string? hex)
        {
            Assert.Throws<ArgumentException>(() => WKB.FromHex(hex!));
        }

        [Fact]
        public void FromHex_ParsesPlainHexToPoint()
        {
            var geometry = Assert.IsType<NtsPoint>(WKB.FromHex(Point12Hex));

            Assert.Equal(1, geometry.X);
            Assert.Equal(2, geometry.Y);
        }

        [Fact]
        public void FromHex_AcceptsCasingSpacingAndDashes()
        {
            Assert.Equal(1, Assert.IsType<NtsPoint>(WKB.FromHex(Separate(Point12Hex, " "))).X);
            Assert.Equal(1, Assert.IsType<NtsPoint>(WKB.FromHex(Separate(Point12Hex, "-"))).X);
            Assert.Equal(1, Assert.IsType<NtsPoint>(WKB.FromHex(Point12Hex.ToLowerInvariant())).X);
        }

        private static string Separate(string hex, string separator)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < hex.Length; i += 2)
            {
                if (i > 0) builder.Append(separator);
                builder.Append(hex, i, 2);
            }

            return builder.ToString();
        }

        [Theory]
        [InlineData("0x")]
        [InlineData("\\x")]
        public void FromHex_PrefixOnly_ThrowsArgumentException(string prefix)
        {
            Assert.Throws<ArgumentException>(() => WKB.FromHex(prefix));
        }

        [Fact]
        public void FromHex_With0xPrefix_Parses()
        {
            Assert.Equal(1, Assert.IsType<NtsPoint>(WKB.FromHex("0x" + Point12Hex)).X);
        }

        [Fact]
        public void FromHex_OddLength_ThrowsArgumentException()
        {
            var exception = Assert.Throws<ArgumentException>(() => WKB.FromHex("ABC"));

            Assert.Contains("even number of characters", exception.Message);
        }

        [Fact]
        public void FromHex_NonHexCharacters_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => WKB.FromHex("ZZ" + Point12Hex.Substring(2)));
        }

        #endregion

        #region FromBytes

        [Fact]
        public void FromBytes_NullArray_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => WKB.FromBytes(null!));
        }

        [Fact]
        public void FromBytes_EmptyArray_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => WKB.FromBytes(Array.Empty<byte>()));
        }

        [Fact]
        public void FromBytes_ParsesLittleEndianPoint()
        {
            var bytes = WKB.ToBytes(Point(1, 2));

            var geometry = Assert.IsType<NtsPoint>(WKB.FromBytes(bytes));

            Assert.Equal(1, geometry.X);
            Assert.Equal(2, geometry.Y);
            Assert.False(geometry.HasZ);
        }

        #endregion

        #region Round trip

        [Theory]
        [InlineData("POINT (1 2)")]
        [InlineData("POINT Z (1 2 3)")]
        [InlineData("LINESTRING (0 0, 3 4)")]
        [InlineData("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))")]
        public void Wkb_RoundTrip_PreservesTheGeometry(string wkt)
        {
            var geometry = WKTBridge(wkt);

            var cycled = WKB.FromBytes(WKB.ToBytes(geometry));

            Assert.Equal(WKB.ToHex(geometry), WKB.ToHex(cycled!));
        }

        private static NtsGeometry WKTBridge(string wkt)
        {
            return WKT.FromText(wkt)!;
        }

        [Fact]
        public void FromHex_PostGisSridHeader_Parses()
        {
            var geometry = WKB.FromHex("SRID=4326;" + Point12Hex);

            Assert.Equal(1, Assert.IsType<NtsPoint>(geometry).X);
        }

        #endregion
    }
}
