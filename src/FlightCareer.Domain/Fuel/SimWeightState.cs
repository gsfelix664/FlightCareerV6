using System.Runtime.InteropServices;

namespace FlightCareer.Domain.Fuel
{
    /// <summary>
    /// Estado das estações de carga (PAYLOAD STATION WEIGHT:1..15) e combustível total EX1 (definição separada).
    /// Atenção: a ordem dos campos deve corresponder exatamente à ordem em SimConnectService (WeightStateRead).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct SimWeightState
    {
        public double PayloadStation1;      // PAYLOAD STATION WEIGHT:1 (Pounds)
        public double PayloadStation2;      // PAYLOAD STATION WEIGHT:2 (Pounds)
        public double PayloadStation3;      // PAYLOAD STATION WEIGHT:3 (Pounds)
        public double PayloadStation4;      // PAYLOAD STATION WEIGHT:4 (Pounds)
        public double PayloadStation5;      // PAYLOAD STATION WEIGHT:5 (Pounds)
        public double PayloadStation6;      // PAYLOAD STATION WEIGHT:6 (Pounds)
        public double PayloadStation7;      // PAYLOAD STATION WEIGHT:7 (Pounds)
        public double PayloadStation8;      // PAYLOAD STATION WEIGHT:8 (Pounds)
        public double PayloadStation9;      // PAYLOAD STATION WEIGHT:9 (Pounds)
        public double PayloadStation10;     // PAYLOAD STATION WEIGHT:10 (Pounds)
        public double PayloadStation11;     // PAYLOAD STATION WEIGHT:11 (Pounds)
        public double PayloadStation12;     // PAYLOAD STATION WEIGHT:12 (Pounds)
        public double PayloadStation13;     // PAYLOAD STATION WEIGHT:13 (Pounds)
        public double PayloadStation14;     // PAYLOAD STATION WEIGHT:14 (Pounds)
        public double PayloadStation15;     // PAYLOAD STATION WEIGHT:15 (Pounds)
        public double FuelTotalGallonsEx1;  // FUEL TOTAL QUANTITY EX1 (Gallons)
        public double FuelTotalWeightEx1;   // FUEL TOTAL QUANTITY WEIGHT EX1 (Pounds)

        public readonly double[] GetPayloadStations() => new[]
        {
            PayloadStation1, PayloadStation2, PayloadStation3, PayloadStation4, PayloadStation5,
            PayloadStation6, PayloadStation7, PayloadStation8, PayloadStation9, PayloadStation10,
            PayloadStation11, PayloadStation12, PayloadStation13, PayloadStation14, PayloadStation15
        };
    }
}
