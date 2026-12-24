#nullable enable
using Autodesk.DesignScript.Runtime;
using CoreNodeModels;
using Dynamo.Graph.Nodes;
using ProtoCore.AST.AssociativeAST;
using System;
using System.Collections.Generic;

namespace DynamoNTS.Dropdowns
{
    /// <summary>
    /// Reusable base class for Dynamo dropdown nodes backed by a .NET <see cref="Enum"/>.
    /// Populates items in declaration order, restores saved selections on graph reload,
    /// and emits a call to <see cref="Parser"/> in the output AST.
    /// </summary>
    /// <typeparam name="TEnum">The enum type exposed by the dropdown.</typeparam>
    [IsVisibleInDynamoLibrary(false)]
    public abstract class EnumerationDropDownBase<TEnum> : DSDropDownBase
        where TEnum : struct, Enum
    {
        /// <summary>
        /// Initializes a new instance of the dropdown node from the library browser.
        /// </summary>
        /// <param name="outputPortName">Name of the single output port.</param>
        protected EnumerationDropDownBase(string outputPortName)
            : base(outputPortName)
        {
        }

        /// <summary>
        /// Initializes a new instance of the dropdown node from saved JSON graph ports.
        /// </summary>
        /// <param name="outputPortName">Name of the single output port.</param>
        /// <param name="inPorts">Deserialized input ports.</param>
        /// <param name="outPorts">Deserialized output ports.</param>
        protected EnumerationDropDownBase(
            string outputPortName,
            IEnumerable<PortModel> inPorts,
            IEnumerable<PortModel> outPorts)
            : base(outputPortName, inPorts, outPorts)
        {
        }

        /// <summary>
        /// Gets the core static parser method that converts the selected member name to <typeparamref name="TEnum"/>.
        /// </summary>
        protected abstract Func<string, TEnum> Parser { get; }

        /// <summary>
        /// Populates dropdown items from <typeparamref name="TEnum"/> member names in declaration order.
        /// </summary>
        /// <param name="currentSelection">Previously selected item name, if any.</param>
        /// <returns><see cref="DSDropDownBase.SelectionState.Restore"/> so saved selections persist.</returns>
        protected override SelectionState PopulateItemsCore(string currentSelection)
        {
            Items.Clear();

            foreach (var name in Enum.GetNames(typeof(TEnum)))
            {
                Items.Add(new DynamoDropDownItem(name, name));
            }

            SelectedIndex = Items.Count > 0 ? 0 : -1;
            return SelectionState.Restore;
        }

        /// <summary>
        /// Builds the output AST calling <see cref="Parser"/> with the currently selected member name.
        /// </summary>
        /// <param name="inputAstNodes">Input AST nodes (unused for standalone dropdowns).</param>
        /// <returns>AST assignment node for output port 0.</returns>
        public override IEnumerable<AssociativeNode> BuildOutputAst(List<AssociativeNode> inputAstNodes)
        {
            if (Items.Count == 0 || SelectedIndex < 0 || SelectedIndex >= Items.Count)
            {
                return new[]
                {
                    AstFactory.BuildAssignment(
                        GetAstIdentifierForOutputIndex(0),
                        AstFactory.BuildNullNode())
                };
            }

            var selectedName = Items[SelectedIndex].Name;
            if (string.IsNullOrEmpty(selectedName))
            {
                return new[]
                {
                    AstFactory.BuildAssignment(
                        GetAstIdentifierForOutputIndex(0),
                        AstFactory.BuildNullNode())
                };
            }

            var functionCall = AstFactory.BuildFunctionCall(
                Parser,
                new List<AssociativeNode> { AstFactory.BuildStringNode(selectedName) });

            return new[]
            {
                AstFactory.BuildAssignment(
                    GetAstIdentifierForOutputIndex(0),
                    functionCall)
            };
        }
    }
}
