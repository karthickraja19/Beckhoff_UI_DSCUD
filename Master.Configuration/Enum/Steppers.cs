using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Configuration
{
    #region List of all Steppers
    /// <summary>List of all I/O steppers (Data\Steppers.json). A stepper driven as an NC axis is a servo, listed in <see cref="Servos"/> and Data\Servos.json instead.</summary>
    public enum Steppers
    {
        Transfer_conveyor_1,
        Transfer_conveyor_2,
        Back_flow_conveyor_1,
        Back_flow_conveyor_2,
        Connection_conveyor_1,
        Connection_conveyor_2,
        Connection_conveyor_3,
        Connection_conveyor_4
    }
    #endregion
}
