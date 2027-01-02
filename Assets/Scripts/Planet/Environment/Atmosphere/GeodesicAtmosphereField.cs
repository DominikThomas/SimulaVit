using System;
using UnityEngine;
using UnityEngine.Serialization;

public enum GeodesicAtmosphericGas { N2 = 0, CO2 = 1, O2 = 2, CH4 = 3, H2 = 4, H2S = 5 }

/// <summary>Authoritative, global well-mixed Geodesic atmospheric inventory.</summary>
[DisallowMultipleComponent]
public sealed partial class GeodesicAtmosphereField : MonoBehaviour
{
    private const int GasCount = 6;
    public const double DefaultAtmosphereInventoryPerBarAuthoring = 1000d;
    [FormerlySerializedAs("atmosphereInventoryPerBar")]
    [SerializeField, Min(1e-6f), Tooltip("Pre-physical-scale authoring capacity represented by one bar. Runtime converts this Unity-volume inventory convention to concentration*km3.")]
    private double atmosphereInventoryPerBarAuthoring = DefaultAtmosphereInventoryPerBarAuthoring;
    [SerializeField] private double physicalAtmosphereInventoryPerBar;
    [SerializeField] private double[] initialPartialPressureBar = new double[GasCount];
    [SerializeField] private double[] inventory = new double[GasCount];
    [SerializeField] private double[] cumulativeNetTransferToOcean = new double[GasCount];
    [SerializeField] private long completedExchangeTicks;
    [SerializeField] private bool initialized;

    public bool IsInitialized => initialized;
    public double AtmosphereInventoryPerBarAuthoring => atmosphereInventoryPerBarAuthoring;
    public double AtmosphereInventoryPerBar => physicalAtmosphereInventoryPerBar;
    public long CompletedExchangeTicks => completedExchangeTicks;
    public long StaticRuntimeMemoryBytes => GasCount * sizeof(double) * 3L;
    public double TotalPressureBar { get { double sum = 0d; for (int i = 0; i < GasCount; i++) { double next = sum + GetPartialPressureBar((GeodesicAtmosphericGas)i); sum = double.IsFinite(next) ? next : double.MaxValue; } return sum; } }
    public double GetInventory(GeodesicAtmosphericGas gas) => Valid(gas) && initialized ? inventory[(int)gas] : 0d;
    public double GetPartialPressureBar(GeodesicAtmosphericGas gas) => physicalAtmosphereInventoryPerBar > 0d ? GetInventory(gas) / physicalAtmosphereInventoryPerBar : 0d;
    public double GetCumulativeNetTransferToOcean(GeodesicAtmosphericGas gas) => Valid(gas) && initialized ? cumulativeNetTransferToOcean[(int)gas] : 0d;

    public void Configure(double inventoryPerBar, double n2, double co2, double o2, double ch4, double h2, double h2s)
    {
        atmosphereInventoryPerBarAuthoring = FinitePositive(inventoryPerBar) ? inventoryPerBar : DefaultAtmosphereInventoryPerBarAuthoring;
        physicalAtmosphereInventoryPerBar = ToPhysicalInventoryPerBar(atmosphereInventoryPerBarAuthoring);
        SetInitial(0, n2); SetInitial(1, co2); SetInitial(2, o2); SetInitial(3, ch4); SetInitial(4, h2); SetInitial(5, h2s);
    }

    public void InitializeForWorld()
    {
        EnsureArrays();
        physicalAtmosphereInventoryPerBar = ToPhysicalInventoryPerBar(atmosphereInventoryPerBarAuthoring);
        for (int i = 0; i < GasCount; i++) { double value = initialPartialPressureBar[i] * physicalAtmosphereInventoryPerBar; inventory[i] = double.IsFinite(value) ? value : double.MaxValue; cumulativeNetTransferToOcean[i] = 0d; }
        completedExchangeTicks = 0; initialized = true;
        Debug.Log($"[GeodesicAtmosphere] authority=Geodesic atmosphere, exchange=surface-L0-only, inventoryPerBarAuthoring={atmosphereInventoryPerBarAuthoring:G6}, physicalInventoryPerBar={physicalAtmosphereInventoryPerBar:G6}, inventoryUnit=concentration*km3, totalPressureBar={TotalPressureBar:G6}, N2={GetPartialPressureBar(GeodesicAtmosphericGas.N2):G6}, CO2={GetPartialPressureBar(GeodesicAtmosphericGas.CO2):G6}, O2={GetPartialPressureBar(GeodesicAtmosphericGas.O2):G6}, CH4={GetPartialPressureBar(GeodesicAtmosphericGas.CH4):G6}, H2={GetPartialPressureBar(GeodesicAtmosphericGas.H2):G6}, H2S={GetPartialPressureBar(GeodesicAtmosphericGas.H2S):G6}", this);
    }

    public void ClearField() { EnsureArrays(); Array.Clear(inventory, 0, GasCount); Array.Clear(cumulativeNetTransferToOcean, 0, GasCount); completedExchangeTicks = 0; initialized = false; }
    internal double CommitExchange(GeodesicAtmosphericGas gas, double requestedToOcean)
    {
        if (!initialized || !Valid(gas) || !double.IsFinite(requestedToOcean)) return 0d;
        int index = (int)gas;
        double actual = requestedToOcean > 0d ? Math.Min(requestedToOcean, inventory[index]) : requestedToOcean;
        inventory[index] = Math.Max(0d, inventory[index] - actual);
        cumulativeNetTransferToOcean[index] += actual;
        return actual;
    }
    internal double AddGeologicalSource(GeodesicAtmosphericGas gas, double requestedInventory)
    {
        if (!initialized || !IsTerrestrialVentGas(gas) || !double.IsFinite(requestedInventory) || requestedInventory <= 0d) return 0d;
        int index = (int)gas;
        double before = inventory[index];
        double after = before + requestedInventory;
        if (!double.IsFinite(after)) after = double.MaxValue;
        inventory[index] = after;
        return after - before;
    }
    internal static bool IsTerrestrialVentGas(GeodesicAtmosphericGas gas)
        => gas == GeodesicAtmosphericGas.CO2 || gas == GeodesicAtmosphericGas.H2 || gas == GeodesicAtmosphericGas.H2S;
    internal void CompleteExchangeTick() => completedExchangeTicks++;
    internal void SetInventoryForTests(GeodesicAtmosphericGas gas, double value) { EnsureArrays(); inventory[(int)gas] = Math.Max(0d, value); initialized = true; }
    public static double ToPhysicalInventoryPerBar(double authoringInventoryPerBar)
    {
        if (!FinitePositive(authoringInventoryPerBar)) return 0d;
        double physical = authoringInventoryPerBar * GeodesicPhysicalScale.PhysicalCubicKilometresPerUnityUnitCubed;
        return double.IsFinite(physical) ? physical : double.MaxValue;
    }
    private void OnDestroy() => ClearField();
    private void SetInitial(int index, double value) { EnsureArrays(); initialPartialPressureBar[index] = double.IsFinite(value) ? Math.Max(0d, value) : 0d; }
    private void EnsureArrays() { if (initialPartialPressureBar == null || initialPartialPressureBar.Length != GasCount) initialPartialPressureBar = new double[GasCount]; if (inventory == null || inventory.Length != GasCount) inventory = new double[GasCount]; if (cumulativeNetTransferToOcean == null || cumulativeNetTransferToOcean.Length != GasCount) cumulativeNetTransferToOcean = new double[GasCount]; }
    private static bool Valid(GeodesicAtmosphericGas gas) => (int)gas >= 0 && (int)gas < GasCount;
    private static bool FinitePositive(double value) => double.IsFinite(value) && value > 0d;
}
