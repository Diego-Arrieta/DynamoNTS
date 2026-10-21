using DynamoNTS.Data;
using System;
using System.Collections.Generic;
using Xunit;

namespace DynamoNTS.Tests.Data
{
    public class NtsRecordTests
    {
        private static NtsAttribute Attribute(string name, object? value)
        {
            return NtsAttribute.ByNameAndValue(name, value);
        }

        #region ByAttributes

        [Fact]
        public void ByAttributes_NullList_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsRecord.ByAttributes(null!));
        }

        [Fact]
        public void ByAttributes_NullEntries_AreSkipped()
        {
            var attributes = new List<NtsAttribute> { Attribute("A", 1), null!, Attribute("B", "x") };

            var record = NtsRecord.ByAttributes(attributes);

            Assert.Equal(2, record.Count);
        }

        [Fact]
        public void ByAttributes_WithoutSchema_InfersSchema()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute>
            {
                Attribute("Name", "A"),
                Attribute("N", 10)
            });

            Assert.Equal(2, record.Count);
            Assert.Equal(2, record.Schema.FieldCount);
            Assert.Equal(new[] { "Name", "N" }, record.Keys.ToArray());
        }

        [Fact]
        public void ByAttributes_DuplicateNames_ThrowsArgumentException()
        {
            var attributes = new List<NtsAttribute> { Attribute("Name", "A"), Attribute("name", "B") };

            Assert.Throws<ArgumentException>(() => NtsRecord.ByAttributes(attributes));
        }

        [Fact]
        public void ByAttributes_WithSchema_CononicalizesNamesAndFillsMissingFields()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Name", NtsFieldType.String),
                NtsField.ByNameAndType("N", NtsFieldType.Integer)
            });

            var record = NtsRecord.ByAttributes(new List<NtsAttribute>
            {
                Attribute("NAME", "A")
            }, schema);

            Assert.Equal(2, record.Count);
            Assert.Equal("A", record.GetValue("Name"));
            Assert.Null(record.GetValue("N"));
            Assert.Equal(schema, record.Schema);
        }

        #endregion

        #region FromDictionary / FromSchema / Empty

        [Fact]
        public void FromDictionary_NullDictionary_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsRecord.FromDictionary(null!));
        }

        [Fact]
        public void FromDictionary_EmptyDictionary_ReturnsEmptyRecord()
        {
            var record = NtsRecord.FromDictionary(new Dictionary<string, object?>());

            Assert.Equal(0, record.Count);
            Assert.Empty(record.Keys);
        }

        [Fact]
        public void FromDictionary_InfersFieldTypesAndCoercesValues()
        {
            var dictionary = new Dictionary<string, object?>
            {
                ["Name"] = "A",
                ["N"] = 10,
                ["F"] = 1.5,
                ["Flag"] = true
            };

            var record = NtsRecord.FromDictionary(dictionary);

            Assert.Equal(4, record.Count);
            Assert.Equal(NtsFieldType.String, record.Schema.FieldByName("Name")!.Type);
            Assert.Equal(NtsFieldType.Integer, record.Schema.FieldByName("N")!.Type);
            Assert.Equal(NtsFieldType.Double, record.Schema.FieldByName("F")!.Type);
            Assert.Equal(NtsFieldType.Boolean, record.Schema.FieldByName("Flag")!.Type);
        }

        [Fact]
        public void FromSchema_CreatesAllNullValues()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("A", NtsFieldType.String),
                NtsField.ByNameAndType("B", NtsFieldType.Integer)
            });

            var record = NtsRecord.FromSchema(schema);

            Assert.Equal(2, record.Count);
            Assert.All(record.Values, v => Assert.Null(v));
        }

        [Fact]
        public void FromSchema_NullSchema_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => NtsRecord.FromSchema(null!));
        }

        [Fact]
        public void Empty_HasNoKeysAndNoFields()
        {
            var record = NtsRecord.Empty();

            Assert.Equal(0, record.Count);
            Assert.Empty(record.Keys);
        }

        #endregion

        #region Key resolution and lookups

        [Fact]
        public void ResolveKey_PrefersSchemaCanonicalCasing()
        {
            var record = NtsRecord.FromSchema(NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("Name", NtsFieldType.String)
            }));

            Assert.Equal("Name", record.ResolveKey("name"));
            Assert.Equal("Name", record.ResolveKey("  Name  "));
        }

        [Fact]
        public void ResolveKey_UnknownName_ReturnsTrimmedInput()
        {
            var record = NtsRecord.Empty();

            Assert.Equal("zz", record.ResolveKey("  zz  "));
        }

        [Fact]
        public void GetValue_LooksUpCaseInsensitive()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Equal("A", record.GetValue("name"));
            Assert.Equal("A", record.GetValueByName("NAME"));
        }

        [Fact]
        public void GetValue_UnknownField_ReturnsNull()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Null(record.GetValueByName("Missing"));
        }

        [Fact]
        public void GetValue_UnsupportedIdentifier_ReturnsNull()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Null(record.GetValue(123));
            Assert.Null(record.GetValue("   "));
        }

        [Fact]
        public void GetAttribute_UnknownField_ReturnsNull()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Null(record.GetAttributeByName("Missing"));
        }

        [Fact]
        public void GetAttribute_ResolvesTypedField()
        {
            var record = NtsRecord.FromDictionary(new Dictionary<string, object?>
            {
                ["N"] = 10
            });

            var attribute = record.GetAttributeByName("N");

            Assert.NotNull(attribute);
            Assert.Equal(NtsFieldType.Integer, attribute!.Type);
            Assert.Equal(10, attribute.Value);
        }

        [Fact]
        public void GetAttributes_ReturnsOneAttributePerSchemaField()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("A", NtsFieldType.String),
                NtsField.ByNameAndType("B", NtsFieldType.Integer)
            });

            var record = NtsRecord.FromSchema(schema);

            var attributes = record.GetAttributes();

            Assert.Equal(2, attributes.Count);
            Assert.Equal(new[] { "A", "B" }, attributes.ConvertAll(a => a.Name).ToArray());
        }

        #endregion

        #region Immutable mutation helpers

        [Fact]
        public void WithValue_ReturnsNewRecordLeavingOriginalUnchanged()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            var updated = record.WithValueByName("Name", "B");

            Assert.Equal("B", updated.GetValue("Name"));
            Assert.Equal("A", record.GetValue("Name"));
            Assert.NotSame(record, updated);
        }

        [Fact]
        public void WithValue_AddsMissingFieldToSchema()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            var updated = record.WithValueByName("Extra", 7);

            Assert.Equal(2, updated.Count);
            Assert.NotNull(updated.Schema.FieldByName("Extra"));
        }

        [Fact]
        public void WithValue_CoercesToSchemaFieldType()
        {
            var schema = NtsSchema.ByFields(new List<NtsField>
            {
                NtsField.ByNameAndType("N", NtsFieldType.Integer)
            });
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("N", 10) }, schema);

            var updated = record.WithValueByName("N", "42");

            Assert.Equal(42, updated.GetValue("N"));
        }

        [Fact]
        public void WithValue_UnsupportedIdentifier_ThrowsArgumentException()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Throws<ArgumentException>(() => record.WithValue(123, "x"));
        }

        [Fact]
        public void WithAttribute_Null_ThrowsArgumentNullException()
        {
            var record = NtsRecord.Empty();

            Assert.Throws<ArgumentNullException>(() => record.WithAttribute(null!));
        }

        [Fact]
        public void WithAttribute_OverridesValueAndReturnsNewInstance()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });
            var attribute = NtsAttribute.ByNameAndValue("Name", "B");

            var updated = record.WithAttribute(attribute);

            Assert.Equal("B", updated.GetValue("Name"));
            Assert.Equal("A", record.GetValue("Name"));
        }

        #endregion

        #region Conversions

        [Fact]
        public void ToDictionary_ReturnsCaseInsensitiveCopy()
        {
            var dictionary = new Dictionary<string, object?> { ["Name"] = "A", ["N"] = 10 };
            var record = NtsRecord.FromDictionary(dictionary);

            var result = record.ToDictionary();

            Assert.Equal(2, result.Count);
            Assert.Equal("A", result["NAME"]);
            result["Name"] = "changed";
            Assert.Equal("A", record.GetValue("Name"));
        }

        [Fact]
        public void ToString_FormatsCountAndKeys()
        {
            var record = NtsRecord.ByAttributes(new List<NtsAttribute> { Attribute("Name", "A") });

            Assert.Equal("NtsRecord(1 Attributes: Name)", record.ToString());
        }

        #endregion
    }
}
