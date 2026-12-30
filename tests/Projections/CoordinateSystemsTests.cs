using DynamoGIS.Projections;
using System;
using Xunit;

namespace DynamoGIS.Tests.Projections
{
    public class CoordinateSystemsTests
    {
        private const string Wgs84Wkt =
            "GEOGCS[\"WGS 84\",DATUM[\"WGS_1984\",SPHEROID[\"WGS 84\",6378137,298.257223563," +
            "AUTHORITY[\"EPSG\",\"7030\"]],AUTHORITY[\"EPSG\",\"6326\"]]," +
            "PRIMEM[\"Greenwich\",0,AUTHORITY[\"EPSG\",\"8901\"]]," +
            "UNIT[\"degree\",0.0174532925199433,AUTHORITY[\"EPSG\",\"9122\"]]," +
            "AUTHORITY[\"EPSG\",\"4326\"]]";

        private const string NoAuthorityWkt =
            "GEOGCS[\"CustomDatum\",DATUM[\"WGS_1984\",SPHEROID[\"WGS 84\",6378137,298.257223563]]," +
            "PRIMEM[\"Greenwich\",0],UNIT[\"degree\",0.0174532925199433]]";

        #region Built-in static systems

        [Fact]
        public void WGS84_ReportsEpsg4326AndStandardName()
        {
            Assert.Equal(4326, NtsCoordinateSystem.ByWgs84().EPSG);
            Assert.Equal("WGS 84", NtsCoordinateSystem.ByWgs84().Name);
        }

        [Fact]
        public void WebMercator_ReportsEpsg3857()
        {
            Assert.Equal(3857, NtsCoordinateSystem.ByWebMercator().EPSG);
            Assert.Equal("WGS 84 / Pseudo-Mercator", NtsCoordinateSystem.ByWebMercator().Name);
        }

        #endregion

        #region ByEPSG

        [Fact]
        public void ByEPSG_CatalogCode_ReturnsSystem()
        {
            var crs = NtsCoordinateSystem.ByEPSG(4326);

            Assert.Equal(4326, crs.EPSG);
            Assert.Equal("WGS 84", crs.Name);
        }

        [Fact]
        public void ByEPSG_LegacyWebMercatorCode_NormalizesToEpsg3857()
        {
            var crs = NtsCoordinateSystem.ByEPSG(900913);

            Assert.Equal(3857, crs.EPSG);
            Assert.True(crs.IsEquivalentTo(NtsCoordinateSystem.ByWebMercator()));
        }

        [Theory]
        [InlineData(32601, "WGS 84 / UTM zone 1N")]
        [InlineData(32660, "WGS 84 / UTM zone 60N")]
        [InlineData(32701, "WGS 84 / UTM zone 1S")]
        [InlineData(32760, "WGS 84 / UTM zone 60S")]
        public void ByEPSG_UtmZones_BuildZoneSystems(int epsg, string expectedName)
        {
            var crs = NtsCoordinateSystem.ByEPSG(epsg);

            Assert.Equal(epsg, crs.EPSG);
            Assert.Equal(expectedName, crs.Name);
        }

        [Fact]
        public void ByEPSG_UnknownCode_ThrowsNotSupportedException()
        {
            var exception = Assert.Throws<NotSupportedException>(() => NtsCoordinateSystem.ByEPSG(9999));

            Assert.Contains("9999", exception.Message);
        }

        #endregion

        #region ByWKT

        [Fact]
        public void ByWKT_ValidGcsString_ExtractsEpsgAuthority()
        {
            var crs = NtsCoordinateSystem.ByWKT(Wgs84Wkt);

            Assert.Equal(4326, crs.EPSG);
            Assert.Equal("WGS 84", crs.Name);
        }

        [Fact]
        public void ByWKT_StringWithoutAuthority_ReportsZeroEpsg()
        {
            var crs = NtsCoordinateSystem.ByWKT(NoAuthorityWkt);

            Assert.Equal(0, crs.EPSG);
            Assert.Equal("CustomDatum", crs.Name);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ByWKT_BlankString_ThrowsArgumentException(string? wkt)
        {
            Assert.Throws<ArgumentException>(() => NtsCoordinateSystem.ByWKT(wkt!));
        }

        [Fact]
        public void ByWKT_InvalidSyntax_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => NtsCoordinateSystem.ByWKT("not a wkt"));
        }

        #endregion

        #region ByWgs84Utm

        [Theory]
        [InlineData(1, true, 32601, "WGS 84 / UTM zone 1N")]
        [InlineData(33, true, 32633, "WGS 84 / UTM zone 33N")]
        [InlineData(33, false, 32733, "WGS 84 / UTM zone 33S")]
        [InlineData(60, false, 32760, "WGS 84 / UTM zone 60S")]
        public void ByWgs84Utm_ValidZone_MapsToEpsgCatalog(int zone, bool isNorth, int expectedEpsg, string expectedName)
        {
            var crs = NtsCoordinateSystem.ByWgs84Utm(zone, isNorth);

            Assert.Equal(expectedEpsg, crs.EPSG);
            Assert.Equal(expectedName, crs.Name);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(61)]
        [InlineData(100)]
        public void ByWgs84Utm_ZoneOutOfRange_ThrowsArgumentOutOfRangeException(int zone)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NtsCoordinateSystem.ByWgs84Utm(zone, true));
        }

        #endregion

        #region IsEquivalentTo

        [Fact]
        public void IsEquivalentTo_SameEpsg_ReturnsTrue()
        {
            Assert.True(NtsCoordinateSystem.ByWgs84().IsEquivalentTo(NtsCoordinateSystem.ByEPSG(4326)));
        }

        [Fact]
        public void IsEquivalentTo_DifferentEpsg_ReturnsFalse()
        {
            Assert.False(NtsCoordinateSystem.ByWgs84().IsEquivalentTo(NtsCoordinateSystem.ByWebMercator()));
        }

        [Fact]
        public void IsEquivalentTo_NullOther_ReturnsFalse()
        {
            Assert.False(NtsCoordinateSystem.ByWgs84().IsEquivalentTo(null));
        }

        [Fact]
        public void IsEquivalentTo_SameSystemFromWkt_ReturnsTrue()
        {
            Assert.True(NtsCoordinateSystem.ByWgs84().IsEquivalentTo(NtsCoordinateSystem.ByWKT(Wgs84Wkt)));
        }

        #endregion
    }
}
