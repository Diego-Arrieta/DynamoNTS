#nullable enable
using Dynamo.Graph.Nodes;
using DynamoNTS.Geometry;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace DynamoNTS.Dropdowns
{
    /// <summary>
    /// Dynamo dropdown node for selecting an <see cref="NtsGeometryType"/> value.
    /// </summary>
    [NodeName("Geometry Type")]
    [NodeCategory("DynamoNTS.Geometry")]
    [NodeDescription("Selects an OGC geometry type (NtsGeometryType) from a dropdown list.")]
    [IsDesignScriptCompatible]
    public class NtsGeometryTypeDropDown : EnumerationDropDownBase<NtsGeometryType>
    {
        /// <summary>
        /// Initializes a new Geometry Type dropdown node from the library browser.
        /// </summary>
        public NtsGeometryTypeDropDown()
            : base("geometryType")
        {
        }

        /// <summary>
        /// Initializes a Geometry Type dropdown node when deserializing a saved graph.
        /// </summary>
        /// <param name="inPorts">Deserialized input ports.</param>
        /// <param name="outPorts">Deserialized output ports.</param>
        [JsonConstructor]
        public NtsGeometryTypeDropDown(
            IEnumerable<PortModel> inPorts,
            IEnumerable<PortModel> outPorts)
            : base("geometryType", inPorts, outPorts)
        {
        }

        /// <inheritdoc />
        protected override Func<string, NtsGeometryType> Parser => NtsGeometryTypes.Parse;
    }
}
