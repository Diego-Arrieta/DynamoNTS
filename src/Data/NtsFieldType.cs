using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DynamoGIS.Data
{
    /// <summary>
    /// Represents standard GIS attribute data types.
    /// </summary>
    public enum NtsFieldType
    {
        /// <summary>Text value, limited by the field length.</summary>
        String,
        /// <summary>Whole number (32-bit).</summary>
        Integer,
        /// <summary>Floating-point number.</summary>
        Double,
        /// <summary>True/false value.</summary>
        Boolean,
        /// <summary>Date and time value.</summary>
        Date
    }
}