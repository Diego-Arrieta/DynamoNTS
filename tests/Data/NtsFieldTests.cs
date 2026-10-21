using DynamoNTS.Data;
using System;
using Xunit;

namespace DynamoNTS.Tests.Data
{
    public class NtsFieldTests
    {
        #region ByNameAndType

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ByNameAndType_BlankName_ThrowsArgumentException(string? name)
        {
            var exception = Assert.Throws<ArgumentException>(
                () => NtsField.ByNameAndType(name!, NtsFieldType.String));

            Assert.Equal("name", exception.ParamName);
        }

        [Fact]
        public void ByNameAndType_NameWithWhitespace_TrimsName()
        {
            var field = NtsField.ByNameAndType("  Caudal  ", NtsFieldType.Double);

            Assert.Equal("Caudal", field.Name);
        }

        [Fact]
        public void ByNameAndType_ExplicitTypeAndLength_IsKept()
        {
            var field = NtsField.ByNameAndType("Name", NtsFieldType.Integer, 100);

            Assert.Equal("Name", field.Name);
            Assert.Equal(NtsFieldType.Integer, field.Type);
            Assert.Equal(100, field.Length);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void ByNameAndType_LengthBelowOne_ClampsToOne(int length)
        {
            var field = NtsField.ByNameAndType("Name", NtsFieldType.String, length);

            Assert.Equal(1, field.Length);
        }

        [Fact]
        public void ByNameAndType_LengthAboveMaximum_ClampsTo254()
        {
            var field = NtsField.ByNameAndType("Name", NtsFieldType.String, 999);

            Assert.Equal(254, field.Length);
        }

        [Fact]
        public void ByNameAndType_NoLengthProvided_UsesDefault50()
        {
            var field = NtsField.ByNameAndType("Name", NtsFieldType.String);

            Assert.Equal(50, field.Length);
        }

        #endregion

        #region InferField

        [Fact]
        public void InferField_NullValues_ReturnsStringWithDefaultLength()
        {
            var field = NtsField.InferField("Name", null!);

            Assert.Equal(NtsFieldType.String, field.Type);
            Assert.Equal(50, field.Length);
        }

        [Fact]
        public void InferField_EmptyValues_ReturnsStringWithDefaultLength()
        {
            var field = NtsField.InferField("Name", Array.Empty<object?>());

            Assert.Equal(NtsFieldType.String, field.Type);
            Assert.Equal(50, field.Length);
        }

        [Fact]
        public void InferField_AllNullEntries_ReturnsStringWithDefaultLength()
        {
            var field = NtsField.InferField("Name", new object?[] { null, null });

            Assert.Equal(NtsFieldType.String, field.Type);
            Assert.Equal(50, field.Length);
        }

        [Fact]
        public void InferField_IntegerValues_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { 1000, 2000, null });

            Assert.Equal(NtsFieldType.Integer, field.Type);
            Assert.Equal(4, field.Length);
        }

        [Fact]
        public void InferField_IntegerAndDouble_ReturnsDoubleType()
        {
            var field = NtsField.InferField("N", new object?[] { 10, 1.5 });

            Assert.Equal(NtsFieldType.Double, field.Type);
        }

        [Fact]
        public void InferField_Short_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { (short)10 });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_Byte_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { (byte)10 });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_SByte_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { (sbyte)10 });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_UShort_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { (ushort)10 });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_LongWithinIntRange_ReturnsIntegerType()
        {
            var field = NtsField.InferField("N", new object?[] { 5L });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_LongBeyondIntRange_IsPromotedToDouble()
        {
            var field = NtsField.InferField("N", new object?[] { 99999999999L });

            Assert.Equal(NtsFieldType.Double, field.Type);
        }

        [Fact]
        public void InferField_UIntBeyondIntRange_IsPromotedToDouble()
        {
            var field = NtsField.InferField("N", new object?[] { 4000000000u });

            Assert.Equal(NtsFieldType.Double, field.Type);
        }

        [Fact]
        public void InferField_Decimal_ReturnsDoubleType()
        {
            var field = NtsField.InferField("N", new object?[] { 1.5m });

            Assert.Equal(NtsFieldType.Double, field.Type);
        }

        [Fact]
        public void InferField_BooleanOnly_ReturnsBooleanType()
        {
            var field = NtsField.InferField("Flag", new object?[] { true, false });

            Assert.Equal(NtsFieldType.Boolean, field.Type);
            Assert.Equal(5, field.Length);
        }

        [Fact]
        public void InferField_BooleanAndInteger_CollapsesToString()
        {
            var field = NtsField.InferField("Mixed", new object?[] { true, 10 });

            Assert.Equal(NtsFieldType.String, field.Type);
        }

        [Fact]
        public void InferField_DateOnly_ReturnsDateType()
        {
            var field = NtsField.InferField("Field", new object?[] { new DateTime(2020, 1, 2) });

            Assert.Equal(NtsFieldType.Date, field.Type);
        }

        [Fact]
        public void InferField_DateAndInteger_CollapsesToString()
        {
            var field = NtsField.InferField("Mixed", new object?[] { new DateTime(2020, 1, 2), 10 });

            Assert.Equal(NtsFieldType.String, field.Type);
        }

        [Fact]
        public void InferField_StringValue_ForcesStringType()
        {
            var field = NtsField.InferField("Cat", new object?[] { "X", "Y" });

            Assert.Equal(NtsFieldType.String, field.Type);
            Assert.Equal(1, field.Length);
        }

        [Fact]
        public void InferField_MixedWithStringValue_ForcesStringType()
        {
            var field = NtsField.InferField("Mixed", new object?[] { 10, "text" });

            Assert.Equal(NtsFieldType.String, field.Type);
        }

        [Fact]
        public void InferField_DbNullEntries_AreSkipped()
        {
            var field = NtsField.InferField("N", new object?[] { DBNull.Value, 1000 });

            Assert.Equal(NtsFieldType.Integer, field.Type);
        }

        [Fact]
        public void InferField_Length_TracksLongestObservedString()
        {
            var field = NtsField.InferField("Name", new object?[] { "Abc", "X", null });

            Assert.Equal(3, field.Length);
        }

        [Fact]
        public void InferField_LengthBeyondMaximum_IsClampedTo254()
        {
            var field = NtsField.InferField("Name", new object?[] { new string('A', 300) });

            Assert.Equal(254, field.Length);
        }

        #endregion

        #region ToString

        [Fact]
        public void ToString_FormatsNameTypeAndLength()
        {
            var field = NtsField.ByNameAndType("Name", NtsFieldType.String, 254);

            Assert.Equal("NtsField(Name, String, Len=254)", field.ToString());
        }

        #endregion
    }
}
