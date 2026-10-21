using DynamoNTS.Data;
using System;
using Xunit;

namespace DynamoNTS.Tests.Data
{
    public class NtsAttributeTests
    {
        private static NtsField Field(NtsFieldType type)
        {
            return NtsField.ByNameAndType("Col", type);
        }

        #region ByField

        [Fact]
        public void ByField_NullField_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsAttribute.ByField(null!, "value"));
        }

        [Fact]
        public void ByField_StringType_KeepsTextValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.String), "Text");

            Assert.Equal("Text", attribute.Value);
        }

        [Fact]
        public void ByField_StringType_CoercesNumbersToText()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.String), 5);

            Assert.Equal("5", attribute.Value);
        }

        [Fact]
        public void ByField_IntegerType_AcceptsIntValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.Integer), 42);

            Assert.Equal(42, attribute.Value);
        }

        [Fact]
        public void ByField_IntegerType_ParsesInvariantStringValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.Integer), "42");

            Assert.Equal(42, attribute.Value);
        }

        [Fact]
        public void ByField_DoubleType_ParsesInvariantStringValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.Double), "3.5");

            Assert.Equal(3.5, attribute.Value);
        }

        [Fact]
        public void ByField_BooleanType_AcceptsBoolValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.Boolean), true);

            Assert.True((bool)attribute.Value!);
        }

        [Fact]
        public void ByField_DateType_ParsesIsoStringValue()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.Date), "2020-01-02");

            Assert.Equal(new DateTime(2020, 1, 2), attribute.Value);
        }

        [Fact]
        public void ByField_NullValue_YieldsNull()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.String), null);

            Assert.Null(attribute.Value);
        }

        [Fact]
        public void ByField_DbNullValue_YieldsNull()
        {
            var attribute = NtsAttribute.ByField(Field(NtsFieldType.String), DBNull.Value);

            Assert.Null(attribute.Value);
        }

        [Fact]
        public void ByField_UnconvertibleValue_ThrowsInvalidCastException()
        {
            var exception = Assert.Throws<InvalidCastException>(
                () => NtsAttribute.ByField(Field(NtsFieldType.Integer), "abc"));

            Assert.Contains("Unable to convert value", exception.Message);
            Assert.NotNull(exception.InnerException);
        }

        [Fact]
        public void ByField_ExposesFieldMetadata()
        {
            var field = NtsField.ByNameAndType("Caudal", NtsFieldType.Double);
            var attribute = NtsAttribute.ByField(field, 1.5);

            Assert.Same(field, attribute.Field);
            Assert.Equal("Caudal", attribute.Name);
            Assert.Equal(NtsFieldType.Double, attribute.Type);
        }

        [Fact]
        public void ToString_FormatsNameValueAndType()
        {
            var attribute = NtsAttribute.ByNameAndValue("Name", "A");

            Assert.Equal("Name: A (String)", attribute.ToString());
        }

        #endregion

        #region ByNameAndValue

        [Fact]
        public void ByNameAndValue_IntegerValue_InfersIntegerType()
        {
            var attribute = NtsAttribute.ByNameAndValue("N", 10);

            Assert.Equal(NtsFieldType.Integer, attribute.Type);
            Assert.Equal(10, attribute.Value);
        }

        [Fact]
        public void ByNameAndValue_DoubleValue_InfersDoubleType()
        {
            var attribute = NtsAttribute.ByNameAndValue("F", 1.5);

            Assert.Equal(NtsFieldType.Double, attribute.Type);
        }

        [Fact]
        public void ByNameAndValue_BooleanValue_InfersBooleanType()
        {
            var attribute = NtsAttribute.ByNameAndValue("Flag", true);

            Assert.Equal(NtsFieldType.Boolean, attribute.Type);
        }

        [Fact]
        public void ByNameAndValue_DateValue_InfersDateType()
        {
            var attribute = NtsAttribute.ByNameAndValue("Dt", new DateTime(2020, 1, 2));

            Assert.Equal(NtsFieldType.Date, attribute.Type);
        }

        [Fact]
        public void ByNameAndValue_LongBeyondIntRange_InfersDoubleType()
        {
            var attribute = NtsAttribute.ByNameAndValue("Big", 99999999999L);

            Assert.Equal(NtsFieldType.Double, attribute.Type);
        }

        [Fact]
        public void ByNameAndValue_TextValue_InfersStringType()
        {
            var attribute = NtsAttribute.ByNameAndValue("Name", "A");

            Assert.Equal(NtsFieldType.String, attribute.Type);
            Assert.Equal("A", attribute.Value);
        }

        [Fact]
        public void ByNameAndValue_NullValue_InfersStringTypeWithNullValue()
        {
            var attribute = NtsAttribute.ByNameAndValue("Name", null);

            Assert.Equal(NtsFieldType.String, attribute.Type);
            Assert.Null(attribute.Value);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ByNameAndValue_BlankName_ThrowsArgumentException(string? fieldName)
        {
            Assert.Throws<ArgumentException>(() => NtsAttribute.ByNameAndValue(fieldName!, "value"));
        }

        #endregion
    }
}
