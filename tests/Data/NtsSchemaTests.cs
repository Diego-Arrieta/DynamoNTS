using DynamoGIS.Data;
using System;
using System.Collections.Generic;
using Xunit;

namespace DynamoGIS.Tests.Data
{
    public class NtsSchemaTests
    {
        private static NtsField Field(string name, NtsFieldType type = NtsFieldType.String)
        {
            return NtsField.ByNameAndType(name, type);
        }

        #region ByFields

        [Fact]
        public void ByFields_NullList_ReturnsEmptySchema()
        {
            var schema = NtsSchema.ByFields(null!);

            Assert.Equal(0, schema.FieldCount);
        }

        [Fact]
        public void ByFields_EmptyList_ReturnsEmptySchema()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>());

            Assert.Equal(0, schema.FieldCount);
        }

        [Fact]
        public void ByFields_ListWithNullEntries_SkipsNulls()
        {
            var fields = new List<NtsField> { Field("A"), null!, Field("B") };

            var schema = NtsSchema.ByFields(fields);

            Assert.Equal(new[] { "A", "B" }, schema.FieldNames.ToArray());
        }

        [Fact]
        public void ByFields_DuplicateNamesCaseInsensitive_ThrowsArgumentException()
        {
            var fields = new List<NtsField> { Field("Name"), Field("name") };

            var exception = Assert.Throws<ArgumentException>(() => NtsSchema.ByFields(fields));

            Assert.Contains("Duplicate field name detected", exception.Message);
            Assert.Contains("name", exception.Message);
        }

        [Fact]
        public void ByFields_PreservesInputOrder()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                Field("Caudal", NtsFieldType.Double),
                Field("Nombre"),
                Field("ID", NtsFieldType.Integer)
            });

            Assert.Equal(new[] { "Caudal", "Nombre", "ID" }, schema.FieldNames.ToArray());
        }

        [Fact]
        public void ByFields_KeepsTypeAndLengthMetadata()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Nombre", NtsFieldType.String, 100)
            });

            var field = schema.FieldByName("Nombre")!;
            Assert.Equal(NtsFieldType.String, field.Type);
            Assert.Equal(100, field.Length);
        }

        #endregion

        #region Empty

        [Fact]
        public void Empty_ReturnsSchemaWithoutFields()
        {
            var schema = NtsSchema.Empty();

            Assert.Equal(0, schema.FieldCount);
            Assert.Empty(schema.FieldNames);
        }

        #endregion

        #region AddField

        [Fact]
        public void AddField_AppendsFieldToNewSchema()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("A") });

            var updated = schema.AddField(Field("B"));

            Assert.Equal(2, updated.FieldCount);
            Assert.Equal(1, schema.FieldCount);
        }

        [Fact]
        public void AddField_NullField_ThrowsArgumentNullException()
        {
            var schema = NtsSchema.Empty();

            Assert.Throws<ArgumentNullException>(() => schema.AddField(null!));
        }

        [Fact]
        public void AddField_DuplicateNameCaseInsensitive_ThrowsArgumentException()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name") });

            var exception = Assert.Throws<ArgumentException>(() => schema.AddField(Field("NAME")));

            Assert.Contains("already exists", exception.Message);
        }

        #endregion

        #region RemoveField

        [Fact]
        public void RemoveField_MatchingNameCaseInsensitive_RemovesField()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name"), Field("N") });

            var updated = schema.RemoveField("NAME");

            Assert.Equal(new[] { "N" }, updated.FieldNames.ToArray());
            Assert.Equal(2, schema.FieldCount);
        }

        [Fact]
        public void RemoveField_UnknownName_IsIgnored()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name") });

            var updated = schema.RemoveField("Missing");

            Assert.Equal(1, updated.FieldCount);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void RemoveField_BlankName_ThrowsArgumentException(string? fieldName)
        {
            var schema = NtsSchema.Empty();

            Assert.Throws<ArgumentException>(() => schema.RemoveField(fieldName!));
        }

        #endregion

        #region FieldByName

        [Fact]
        public void FieldByName_CaseInsensitiveMatch_FindsField()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name") });

            var field = schema.FieldByName("NAME");

            Assert.NotNull(field);
            Assert.Equal("Name", field!.Name);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Missing")]
        public void FieldByName_BlankOrUnknown_ReturnsNull(string? fieldName)
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name") });

            Assert.Null(schema.FieldByName(fieldName!));
        }

        #endregion

        #region Defensive copies

        [Fact]
        public void Fields_ReturnsDefensiveCopy()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("A"), Field("B") });

            schema.Fields.Clear();

            Assert.Equal(2, schema.FieldCount);
        }

        [Fact]
        public void FieldNames_ReturnsDefensiveCopy()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("A"), Field("B") });

            schema.FieldNames.Clear();

            Assert.Equal(2, schema.FieldCount);
        }

        #endregion

        #region ToString

        [Fact]
        public void ToString_FormatsCountAndFieldNames()
        {
            var schema = NtsSchema.ByFields(new List<NtsField> { Field("Name") });

            Assert.Equal("NtsSchema(1 Fields: Name)", schema.ToString());
        }

        #endregion
    }
}
