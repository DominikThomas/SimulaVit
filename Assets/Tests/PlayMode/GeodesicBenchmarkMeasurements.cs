using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

internal static class GeodesicBenchmarkMeasurements
{
    private const string PassiveHorizontal = "passive_horizontal_";
    private static readonly string[] Metabolisms =
    {
        "hydrogenotrophy_avg", "sulfur_chemosynthesis_avg", "fermentation_avg", "photosynthesis_avg",
        "saprotrophy_avg", "methanogenesis_avg", "methanotrophy_avg", "predation_avg"
    };
    private static readonly string[] Locomotions = { "passive_avg", "amoeboid_avg", "flagellar_avg", "anchored_avg" };
    private static readonly (string Metric, string Column)[] StageCosts =
    {
        ("passive_ms_per_step", "passive_movement_including_visual_targets_avg_ms"),
        ("horizontal_ms_per_step", "GeodesicBiology.PassiveMovement.KinematicsAndBoundary_avg_ms"),
        ("radial_pose_ms_per_step", "GeodesicBiology.PassiveMovement.VisualTarget_avg_ms"),
        ("passive_vertical_events_ms_per_step", "GeodesicBiology.PassiveMovement.VerticalEvents_avg_ms"),
        ("active_ms_per_step", "active_movement_including_sensing_avg_ms"),
        ("active_sensing_ms_per_step", "GeodesicBiology.ActiveMovement.Sensing_avg_ms"),
        ("active_vertical_ms_per_step", "GeodesicBiology.ActiveMovement.Vertical_avg_ms"),
        ("lifecycle_ms_per_step", "biology_lifecycle_and_founders_avg_ms"),
        ("lifecycle_loop_ms_per_step", "GeodesicBiology.LifecycleReproduction_avg_ms"),
        ("reactions_ms_per_step", "biology_reactions_including_competition_avg_ms"),
        ("abiotic_chemistry_ms_per_step", "abiotic_chemistry_avg_ms"),
        ("environment_ms_per_step", "ocean_transport_and_environment_avg_ms")
    };
    private static readonly string[] WorkCounters =
    {
        "lifecycle_births", "lifecycle_deaths", "active_organism_steps", "active_senses", "active_integration_steps", "active_vertical_trials",
        "active_habitat_observations", "active_boundary_searches", "active_neighbor_evaluations", "active_cell_crossings",
        "active_reference_slots", "active_optimized_slots", "active_callback_fallbacks", "active_exceptional_fallbacks",
        "active_vertical_arrivals", "active_depth_rejections", "active_entry_repairs",
        "active_zero_substep_slots", "active_single_substep_slots", "active_multi_substep_slots",
        "chemistry_ticks", "chemistry_candidates_processed", "chemistry_nodes_processed", "predation_searches",
        "predation_candidates_examined", "predation_capture_attempts", "predation_captures", "lifecycle_thermal_evaluated",
        "lifecycle_thermal_captured_prey_bypassed", "lifecycle_thermal_cache_hits_sampled", "lifecycle_thermal_cache_misses_sampled",
        "lifecycle_thermal_cache_key_invalidations_sampled", "lifecycle_thermal_candidates_sampled", "lifecycle_thermal_influence_evaluations_sampled",
        PassiveHorizontal + "reference_batches", PassiveHorizontal + "staged_batches",
        PassiveHorizontal + "burst_sequential_batches", PassiveHorizontal + "burst_parallel_batches",
        PassiveHorizontal + "reference_fallback_batches", PassiveHorizontal + "staged_fallback_batches",
        PassiveHorizontal + "due_inputs", PassiveHorizontal + "processed_inputs", PassiveHorizontal + "searches",
        PassiveHorizontal + "neighbor_visits", PassiveHorizontal + "crossings", PassiveHorizontal + "coast_rejections",
        PassiveHorizontal + "layer_remaps", "passive_radial_pose_updates", "passive_radial_pose_fast_paths",
        "passive_radial_pose_full_paths", "passive_radial_pose_repairs"
    };

    internal sealed class Row
    {
        private readonly Dictionary<string, int> columns;
        private readonly string[] cells;
        public readonly int Number;
        public readonly double Frames, Steps, Real, Simulated, Start, End;
        public IEnumerable<string> Columns => columns.Keys;

        public Row(Dictionary<string, int> columns, string[] cells, int number)
        {
            this.columns = columns;
            this.cells = cells;
            Number = number;
            Frames = Required("frames");
            Steps = Required("steps_executed");
            Real = Required("real_seconds");
            Simulated = Required("simulated_seconds");
            End = Required("end_simulated_seconds");
            Start = End - Simulated;
        }

        public string Text(string name) => columns.TryGetValue(name, out int index) ? cells[index]
            : throw new InvalidDataException("Missing recorder CSV column " + name);

        public double? Value(string name)
        {
            string value = Text(name);
            if (value == "n/a") return null;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed))
                return parsed;
            throw new InvalidDataException($"Invalid recorder CSV value for {name} in window {Number}.");
        }

        public double Required(string name) => Value(name) ?? throw new InvalidDataException($"No data for {name} in window {Number}.");
    }

    public static List<Row> Read(string path, int completeWindows)
    {
        using var reader = File.OpenText(path);
        string header = reader.ReadLine() ?? throw new InvalidDataException("The recorder CSV has no header.");
        var columns = header.Split(',').Select((name, index) => (name, index)).ToDictionary(pair => pair.name, pair => pair.index);
        var rows = new List<Row>();
        string line;
        double lastFrame = 0;
        double lastAge = 0;
        while ((line = reader.ReadLine()) != null)
        {
            string[] cells = line.Split(',');
            if (cells.Length != columns.Count) throw new InvalidDataException("The recorder CSV contains a truncated row.");
            var row = new Row(columns, cells, rows.Count + 1);
            double endFrame = row.Required("end_frame");
            if (row.Frames < 1 || row.Real < 0 || row.Simulated < 0 || row.Steps < 0 || endFrame <= lastFrame ||
                row.End < lastAge || (rows.Count > 0 && Math.Abs(row.Start - lastAge) > 0.00006))
                throw new InvalidDataException($"The recorder clock or frame count is invalid in window {row.Number}.");
            lastAge = row.End;
            lastFrame = endFrame;
            rows.Add(row);
        }
        if (rows.Count < completeWindows || rows.Count > completeWindows + 1)
            throw new InvalidDataException($"The recorder flushed {rows.Count} rows for {completeWindows} completed windows.");
        return rows;
    }

    public static void CheckBackend(List<Row> rows, PassiveMovementExecutionMode backend, int speed, bool detailed,
        PassiveRadialPoseExecutionMode radialPose, ActiveMovementExecutionMode active)
    {
        string expected = backend switch
        {
            PassiveMovementExecutionMode.ReferenceManaged => "reference_batches",
            PassiveMovementExecutionMode.BurstParallel => "burst_parallel_batches",
            PassiveMovementExecutionMode.BurstSequential => "burst_sequential_batches",
            _ => throw new ArgumentOutOfRangeException(nameof(backend))
        };
        var batchColumns = new[] { "reference_batches", "staged_batches", "burst_sequential_batches", "burst_parallel_batches" };
        foreach (var row in rows)
        {
            double due = row.Required(PassiveHorizontal + "due_inputs");
            double batches = row.Required(PassiveHorizontal + expected);
            if (row.Text("passive_movement_execution_mode") != backend.ToString() ||
                row.Text("passive_radial_pose_execution_mode") != radialPose.ToString() ||
                row.Text("active_movement_execution_mode") != active.ToString() ||
                row.Text("lifecycle_thermal_sampling_mode") != nameof(LifecycleThermalSamplingMode.Optimized) ||
                row.Text("lifecycle_thermal_execution_mode") != nameof(LifecycleThermalExecutionMode.OptimizedManaged) ||
                row.Required("passive_movement_parallel_batch_size") != 64 || row.Required("passive_movement_minimum_native_count") != 0 ||
                row.Required("requested_speed_avg") != speed ||
                row.Required("detailed_slot_stride") != (detailed ? GeodesicPerformanceMarkers.SlotSampleStride : 0))
                throw new InvalidDataException($"Unexpected effective mode or speed in window {row.Number}.");
            if (due < 0 || due != row.Required(PassiveHorizontal + "processed_inputs") || (due > 0) != (batches > 0) ||
                row.Required(PassiveHorizontal + "reference_fallback_batches") != 0 ||
                row.Required(PassiveHorizontal + "staged_fallback_batches") != 0 ||
                batchColumns.Any(column => column != expected && row.Required(PassiveHorizontal + column) != 0))
                throw new InvalidDataException($"Unexpected {backend} batch, incomplete work or fallback in window {row.Number}.");
            double referenceSlots = row.Required("active_reference_slots"), optimizedSlots = row.Required("active_optimized_slots");
            double callbackFallbacks = row.Required("active_callback_fallbacks"), exceptionalFallbacks = row.Required("active_exceptional_fallbacks");
            if (referenceSlots < 0 || optimizedSlots < 0 || callbackFallbacks != 0 ||
                (active == ActiveMovementExecutionMode.ReferenceManaged && (optimizedSlots != 0 || exceptionalFallbacks != 0)) ||
                (active == ActiveMovementExecutionMode.OptimizedManaged && exceptionalFallbacks != referenceSlots))
                throw new InvalidDataException($"Unexpected active movement execution or fallback in window {row.Number}.");
            if (detailed)
            {
                double updates = row.Required("passive_radial_pose_updates");
                double fastPaths = row.Required("passive_radial_pose_fast_paths");
                double fullPaths = row.Required("passive_radial_pose_full_paths");
                double repairs = row.Required("passive_radial_pose_repairs");
                if (updates != fastPaths + fullPaths || fastPaths < 0 || repairs < 0 || repairs > fullPaths ||
                    (radialPose == PassiveRadialPoseExecutionMode.ReferenceManaged && fastPaths != 0))
                    throw new InvalidDataException($"Unexpected {radialPose} work counts in window {row.Number}.");
            }
        }
    }

    public static void CheckHeadlessWindows(Row[] rows, int frames, int stepsPerFrame)
    {
        if (rows.Length < 2 || rows.Any(row => row.Text("benchmark_environment") != GeodesicBenchmarkEnvironment.Headless ||
            row.Text("benchmark_timestep_policy") != GeodesicBenchmarkEnvironment.Fixed || row.Frames != frames ||
            row.Steps != frames * stepsPerFrame || Math.Abs(row.Simulated - row.Steps * (double)ReplicatorSimulationPipeline.BenchmarkStepSeconds) > 0.00006))
            throw new InvalidDataException("Headless recording did not contain complete fixed-step windows.");
        if (rows[^1].Required("end_transport_ticks") <= rows[0].Required("end_transport_ticks") ||
            rows[^1].Required("end_thermal_integrated_seconds") <= rows[0].Required("end_thermal_integrated_seconds"))
            throw new InvalidDataException("Headless ocean transport or temperature did not advance through the measured windows.");
    }

    internal static void CheckRecordingContext(IEnumerable<Row> rows, string environment, string timestepPolicy, string context, string recordingLevel)
    {
        foreach (Row row in rows)
            if (row.Text("benchmark_environment") != environment || row.Text("benchmark_timestep_policy") != timestepPolicy ||
                row.Text("benchmark_context") != context || row.Text("benchmark_recording_level") != recordingLevel)
                throw new InvalidDataException($"Benchmark environment, timestep, context or recording level differs in window {row.Number}.");
    }

    internal static void CheckRenderedLifecycleWindows(Row[] rows)
    {
        if (rows.Length < 3 || rows.Any(row => row.Text("benchmark_environment") != GeodesicBenchmarkEnvironment.Rendered ||
            row.Text("benchmark_timestep_policy") != GeodesicBenchmarkEnvironment.Adaptive ||
            row.Frames <= 0 || row.Steps <= 0 || row.Simulated <= 0))
            throw new InvalidDataException("Rendered lifecycle profiling requires complete adaptive measurement windows.");
        if (rows[^1].Required("end_transport_ticks") <= rows[0].Required("end_transport_ticks") ||
            rows[^1].Required("end_thermal_integrated_seconds") <= rows[0].Required("end_thermal_integrated_seconds"))
            throw new InvalidDataException("Rendered lifecycle profiling lacks continuing transport or thermal publications.");
    }

    internal static Statistics QualifyLifecycleProfile(Row[] rows, GeodesicBenchmarkWorkload workload,
        GeodesicBenchmarkSettings settings, int framesPerWindow)
    {
        foreach (Row[] span in QualifiedSpans(rows, workload, activeExperiment: false).OrderByDescending(span => span.Length))
        {
            double tolerance = 0.00005 * span.Length;
            if (span.Length < 3 || span.Sum(row => row.Real) + tolerance < settings.minimumMeasuredRealSeconds ||
                span[^1].End < settings.targetSimulatedAge ||
                span[^1].End - span[0].Start < settings.minimumMeasuredSimulatedSeconds)
                continue;

            if (framesPerWindow > 0) CheckHeadlessWindows(span, framesPerWindow, workload.Speed);
            else CheckRenderedLifecycleWindows(span);
            var statistics = new Statistics(span);
            CheckLifecycleProfileWork(statistics.Metrics, workload.Mixed, workload.Detailed);
            CheckLifecycleAttribution(span, workload.Detailed);
            return statistics;
        }

        throw new InvalidDataException("No continuous profiling window met the population, composition and measurement minima.");
    }

    internal static void CheckLifecycleProfileWork(IReadOnlyDictionary<string, double?> metrics, bool mixed, bool detailed = true)
    {
        if (metrics["lifecycle_loop_ms_per_step"] is not > 0 ||
            metrics[detailed ? "lifecycle_thermal_evaluated" : "lifecycle_benchmark_evaluated"] is not > 0 ||
            metrics["passive_horizontal_burst_parallel_batches"] is not > 0 || metrics["reactions_ms_per_step"] is not > 0 ||
            metrics["chemistry_ticks"] is not > 0)
            throw new InvalidDataException("Profiling windows lack lifecycle, thermal, passive movement, reaction or chemistry work.");

        if (detailed && (!metrics.TryGetValue("GeodesicBiology.Lifecycle.TemperatureAndVents_samples", out var temperatureSamples) ||
            temperatureSamples is not > 0 || !metrics.TryGetValue("GeodesicBiology.Lifecycle.ThermalExposureAndEligibility_samples",
                out var exposureSamples) || exposureSamples is not > 0))
            throw new InvalidDataException("Detailed profiling windows lack thermal samples.");

        if (mixed && (metrics["active_reference_slots"] is not > 0 || metrics["active_integration_steps"] is not > 0 ||
            metrics["active_locomotion_share"] is not > 0 || metrics["passive_avg"] is not > 0 ||
            metrics["lifecycle_births"] is not > 0 || metrics["lifecycle_deaths"] is not > 0))
            throw new InvalidDataException("Mixed profiling windows lack active and passive participation or birth and death activity.");

        if ((metrics["predation_avg"] is > 0 && metrics[detailed ? "predation_searches" : "lifecycle_benchmark_predation_searches"] is not > 0) ||
            metrics[detailed ? "predation_captures" : "lifecycle_benchmark_predation_captures"] !=
            metrics[detailed ? "lifecycle_thermal_captured_prey_bypassed" : "lifecycle_benchmark_captured_prey_bypassed"])
            throw new InvalidDataException("Profiling windows lack expected predation work or have inconsistent captured-prey counts.");
    }

    private static void CheckLifecycleAttribution(Row[] rows, bool detailed)
    {
        const string stage = "GeodesicBiology.Lifecycle.Attribution.";
        foreach (Row row in rows)
        {
            double? inputs = row.Value(stage + "TemperatureInputs_samples");
            if (!detailed)
            {
                if (inputs.HasValue) throw new InvalidDataException("Basic profiling recorded Detailed lifecycle samples.");
                continue;
            }
            if (inputs != row.Required("GeodesicBiology.Lifecycle.TemperatureAndVents_samples") ||
                inputs != row.Required(stage + "ThermalEvaluate_samples") ||
                inputs != row.Required(stage + "TemperatureBackground_samples") + row.Required(stage + "TemperatureSlotProbe_samples")
                    + row.Required("lifecycle_attribution_InvalidHabitat_sampled") ||
                row.Required(stage + "TemperatureSlotMiss_samples") != row.Required("lifecycle_thermal_cache_misses_sampled") ||
                row.Required("lifecycle_benchmark_evaluated") != row.Required("lifecycle_thermal_evaluated") ||
                row.Required("lifecycle_benchmark_predation_captures") != row.Required("predation_captures"))
                throw new InvalidDataException($"Lifecycle attribution sample or workload counts disagree in window {row.Number}.");
        }
    }

    internal static void CheckVisualProfile(Statistics stats, bool detailed)
    {
        CheckLifecycleProfileWork(stats.Metrics, mixed: true, detailed: detailed);
        Row first = stats.Rows[0], last = stats.Rows[^1];
        if (last.Required("end_transport_ticks") <= first.Required("end_transport_ticks") ||
            last.Required("end_thermal_integrated_seconds") <= first.Required("end_thermal_integrated_seconds"))
            throw new InvalidDataException("Rendered profiling windows lack continuing transport or thermal publications.");

        foreach (Row row in stats.Rows)
        {
            if (row.Text("benchmark_environment") != GeodesicBenchmarkEnvironment.Rendered ||
                row.Text("benchmark_timestep_policy") != GeodesicBenchmarkEnvironment.Adaptive ||
                row.Required("ReplicatorRenderSystem.RenderAgents_avg_ms") <= 0 ||
                row.Required("ReplicatorManager.VisualSync_avg_ms") <= 0)
                throw new InvalidDataException($"Rendered profiling lacks the adaptive scheduler or organism rendering in window {row.Number}.");
            ValidateRenderCounters(row, detailed);
        }
    }

    internal static void CheckPreparation(Statistics stats, VisualPreparationExecutionMode expected)
    {
        CheckVisualProfile(stats, detailed: false);
        foreach (Row row in stats.Rows)
            ValidatePreparationCounters(row, expected);
    }

    internal static void ValidatePreparationCounters(Row row, VisualPreparationExecutionMode expected)
    {
        const string prefix = "visual_preparation_";
        string mode = expected.ToString();
        double organisms = row.Required(prefix + "organisms"), optimized = row.Required(prefix + "optimized_passives");
        double reference = row.Required(prefix + "reference_organisms"), fallback = row.Required(prefix + "passive_fallbacks");
        double records = row.Required(prefix + "records"), draws = row.Required(prefix + "draw_calls");
        double growth = row.Required(prefix + "growth_updates"), division = row.Required(prefix + "dividing");
        bool exercisesExpectedPath = expected == VisualPreparationExecutionMode.OptimizedManaged ? optimized > 0 : optimized == 0 && fallback == 0;
        if (row.Text(prefix + "execution_mode") != mode || row.Text(prefix + "actual_mode") != mode || !exercisesExpectedPath ||
            organisms <= 0 || optimized + reference != organisms || reference < 0 || fallback < 0 || fallback > reference ||
            records < organisms || records > 2 * organisms || draws < row.Frames || records > draws * ReplicatorRenderSystem.BatchCapacity ||
            growth < optimized || growth > organisms || division < 0 || division > growth)
            throw new InvalidDataException($"Visual preparation execution or instance counts disagree in window {row.Number}.");
    }

    internal static void ValidateRenderCounters(Row row, bool detailed)
    {
        double? draws = row.Value("replicator_draw_calls");
        if (!detailed)
        {
            if (draws.HasValue || row.Value("replicator_flush_avg_ms").HasValue || row.Value("frame_timing_gpu_samples").HasValue)
                throw new InvalidDataException("Basic profiling recorded Detailed rendering data.");
            return;
        }

        double organisms = row.Required("replicator_organisms"), records = row.Required("replicator_records");
        double growth = row.Required("replicator_growth_updates"), dividing = row.Required("replicator_dividing");
        if (draws is not > 0 || organisms <= 0 || records < organisms || records > 2 * organisms ||
            records > draws * ReplicatorRenderSystem.BatchCapacity || growth < 0 || growth > organisms || dividing < 0 || dividing > growth ||
            row.Required("replicator_color_array_calls") != draws * ReplicatorRenderSystem.ColorPropertiesPerBatch ||
            row.Required("replicator_color_array_bytes") != draws * ReplicatorRenderSystem.ColorPropertiesPerBatch *
                ReplicatorRenderSystem.BatchCapacity * ReplicatorRenderSystem.ColorBytes ||
            row.Required("replicator_active_matrix_bytes") != records * ReplicatorRenderSystem.MatrixBytes ||
            row.Required("replicator_flush_samples") != draws || row.Required("replicator_set_color_arrays_samples") != draws ||
            row.Required("replicator_draw_api_samples") != draws || row.Required("replicator_flush_avg_ms") <= 0)
            throw new InvalidDataException($"Rendered profiling has inconsistent batch or timing counts in window {row.Number}.");
    }

    internal sealed class Statistics
    {
        public readonly Row[] Rows;
        public readonly SortedDictionary<string, double?> Metrics = new(StringComparer.Ordinal);
        public double Start => Rows[0].Start;
        public double End => Rows[Rows.Length - 1].End;
        public readonly double Real, Simulated, Steps, Frames;

        public Statistics(Row[] rows)
        {
            Rows = rows;
            Real = rows.Sum(row => row.Real);
            Simulated = rows.Sum(row => row.Simulated);
            Steps = rows.Sum(row => row.Steps);
            Frames = rows.Sum(row => row.Frames);
            if (rows.Length == 0) return;

            Metrics["real_seconds"] = Real;
            Metrics["real_seconds_window_min"] = rows.Min(row => row.Real);
            Metrics["real_seconds_window_max"] = rows.Max(row => row.Real);
            Metrics["capacity_limited_windows"] = Total("window_capacity_reached", _ => 1);
            Metrics["simulated_seconds"] = Simulated;
            Metrics["steps"] = Steps;
            Metrics["frames"] = Frames;
            Metrics["mean_step_sim_seconds"] = Ratio(Simulated, Steps);
            Metrics["actual_speed"] = Ratio(Simulated, Real);
            Metrics["fps"] = Ratio(Frames, Real);
            Metrics["frame_mean_ms"] = Ratio(Real * 1000, Frames);
            Metrics["cpu_main_thread_mean_ms"] = Mean("cpu_main_thread_avg_ms", row => row.Required("cpu_samples"));
            Metrics["gc_bytes_per_frame"] = Mean("gc_bytes_per_frame", row => row.Required("gc_samples"));
            Metrics["population_avg"] = Mean("population_avg", row => row.Frames);
            Metrics["population_avg_window_min"] = rows.Min(row => row.Required("population_avg"));
            Metrics["population_avg_window_max"] = rows.Max(row => row.Required("population_avg"));
            Metrics["active_chemistry_nodes_avg"] = Mean("active_chemistry_nodes_avg", row => row.Frames);
            Metrics["simulation_ms_per_step"] = Ratio(Total("simulation_cpu_ms_per_step", row => row.Steps), Steps);
            Metrics["simulation_ms_per_simulated_second"] = Ratio(Total("simulation_cpu_ms_per_step", row => row.Steps), Simulated);
            foreach (string column in new[] { "ReplicatorManager.VisualSync_avg_ms", "ReplicatorRenderSystem.RenderAgents_avg_ms",
                "rendering_visual_sync_avg_ms", "ReplicatorManager.Telemetry_avg_ms", "ReplicatorManager.Hud_avg_ms", "SimulationPerformanceAnalyzer.Sample_avg_ms",
                "GeodesicOceanFe2Visual.Update_avg_ms", "GeodesicOceanSedimentVisual.Update_avg_ms", "VentVisualizer.LateUpdate_avg_ms" })
                Metrics[column] = Mean(column, row => row.Frames);
            foreach (string column in rows[0].Columns.Where(column => column.StartsWith("replicator_", StringComparison.Ordinal)))
                Metrics[column] = column.EndsWith("_avg_ms", StringComparison.Ordinal) ? Mean(column, row => row.Frames) : Total(column, _ => 1);
            if (rows[0].Columns.Contains("visual_preparation_organisms"))
            {
                foreach (string column in rows[0].Columns.Where(column => column.StartsWith("visual_preparation_", StringComparison.Ordinal) &&
                    !column.EndsWith("_mode", StringComparison.Ordinal)))
                    Metrics[column] = Total(column, _ => 1);
                double? visualSyncNs = Metrics["ReplicatorManager.VisualSync_avg_ms"] * Frames * 1e6;
                Metrics["visual_preparation_ns_per_organism"] = Ratio(visualSyncNs, Metrics["visual_preparation_organisms"].GetValueOrDefault());
                Metrics["visual_preparation_ns_per_record"] = Ratio(visualSyncNs, Metrics["visual_preparation_records"].GetValueOrDefault());
            }
            if (rows[0].Columns.Contains("replicator_flush_avg_ms"))
            {
                Metrics["replicator_preparation_remainder_ms"] = Metrics["ReplicatorRenderSystem.RenderAgents_avg_ms"] - Metrics["replicator_flush_avg_ms"];
                foreach (string column in rows[0].Columns.Where(column =>
                    (column.StartsWith("frame_timing_", StringComparison.Ordinal) || column.StartsWith("scene_", StringComparison.Ordinal)) &&
                    column.EndsWith("_samples", StringComparison.Ordinal) && !column.EndsWith("_rejected_samples", StringComparison.Ordinal)))
                {
                    string prefix = column.Substring(0, column.Length - "_samples".Length);
                    string average = prefix + (prefix.StartsWith("frame_timing_", StringComparison.Ordinal) ? "_avg_ms" : "_avg");
                    Metrics[column] = Total(column, _ => 1);
                    Metrics[average] = Mean(average, row => row.Value(column) ?? 0);
                }
                if (rows[0].Columns.Contains("frame_timing_gpu_rejected_samples"))
                    Metrics["frame_timing_gpu_rejected_samples"] = Total("frame_timing_gpu_rejected_samples", _ => 1);
            }
            foreach (string column in new[] { "frame_p95_ms", "cpu_main_thread_p95_ms" })
            {
                Metrics[column + "_window_min"] = rows.Min(row => row.Value(column));
                Metrics[column + "_window_max"] = rows.Max(row => row.Value(column));
            }
            foreach (string column in Metabolisms) Metrics[column] = Mean(column, row => row.Frames);
            foreach (string column in Locomotions) Metrics[column] = Mean(column, row => row.Steps);
            Metrics["active_locomotion_share"] = Share(Metrics, Locomotions, "amoeboid_avg") + Share(Metrics, Locomotions, "flagellar_avg");
            foreach (var stage in StageCosts) Metrics[stage.Metric] = Ratio(Total(stage.Column, row => row.Frames), Steps);
            foreach (string column in WorkCounters) Metrics[column] = Total(column, _ => 1);
            foreach (string column in rows[0].Columns.Where(column => column.StartsWith("lifecycle_benchmark_", StringComparison.Ordinal) ||
                column.StartsWith("lifecycle_attribution_", StringComparison.Ordinal)))
                Metrics[column] = Total(column, _ => 1);
            double? lifecycleMs = Metrics["lifecycle_loop_ms_per_step"] * Steps;
            double? lifecycleVisits = Metrics["lifecycle_thermal_evaluated"] + Metrics["lifecycle_thermal_captured_prey_bypassed"];
            if (!lifecycleVisits.HasValue && Metrics.TryGetValue("lifecycle_benchmark_evaluated", out var evaluated))
                lifecycleVisits = evaluated + Metrics["lifecycle_benchmark_captured_prey_bypassed"];
            Metrics["lifecycle_loop_ms_per_simulated_second"] = Ratio(lifecycleMs, Simulated);
            Metrics["lifecycle_loop_us_per_visited_slot"] = Ratio(lifecycleMs * 1000, lifecycleVisits.GetValueOrDefault());
            Metrics["lifecycle_visited_slots_per_step"] = Ratio(lifecycleVisits, Steps);
            Metrics["lifecycle_growth_gate_entries"] = lifecycleVisits - Metrics["lifecycle_deaths"];
            double? activeMs = Metrics["active_ms_per_step"] * Steps;
            Metrics["active_ms_per_simulated_second"] = Ratio(activeMs, Simulated);
            Metrics["active_us_per_organism_step"] = Ratio(activeMs * 1000, Metrics["active_organism_steps"].GetValueOrDefault());
            Metrics["active_us_per_integration_substep"] = Ratio(activeMs * 1000, Metrics["active_integration_steps"].GetValueOrDefault());
            if (rows[0].Columns.Contains("end_transport_ticks"))
            {
                Metrics["end_transport_ticks"] = rows[^1].Required("end_transport_ticks");
                Metrics["end_thermal_integrated_seconds"] = rows[^1].Required("end_thermal_integrated_seconds");
                if (rows[0].Columns.Contains("GeodesicOceanResource.Suspended.Mixing_avg_ms"))
                {
                    double ticks = Metrics["chemistry_ticks"].GetValueOrDefault();
                    Metrics["suspended_mixing_ms_per_tick"] = Ratio(Total("GeodesicOceanResource.Suspended.Mixing_avg_ms", row => row.Frames), ticks);
                    Metrics["resource_transport_ms_per_tick"] = Ratio(Total("GeodesicOceanResource.Transport_avg_ms", row => row.Frames), ticks);
                    Metrics["resource_update_ms_per_tick"] = Ratio(Total("GeodesicOceanResource.Update_avg_ms", row => row.Frames), ticks);
                    Metrics["environment_update_ms_per_simulated_second"] = Ratio(
                        Total("GeodesicOceanResource.Update_avg_ms", row => row.Frames) +
                        Total("GeodesicTemperature.Update_avg_ms", row => row.Frames), Simulated);
                }
            }
            Metrics["radial_pose_us_per_update"] = Ratio(Metrics["radial_pose_ms_per_step"] * Steps * 1000,
                Metrics["passive_radial_pose_updates"].GetValueOrDefault());
            Metrics["horizontal_us_per_due_input"] = Ratio(Metrics["horizontal_ms_per_step"] * Steps * 1000,
                Metrics[PassiveHorizontal + "due_inputs"].GetValueOrDefault());
            foreach (string field in new[] { "staging_capacity", "native_staging_bytes", "slot_map_bytes", "world_mirror_bytes", "world_setup_ms", "first_native_dispatch_ms" })
                Metrics[PassiveHorizontal + field + "_max"] = rows.Max(row => row.Value(PassiveHorizontal + field));

            if (rows[0].Required("detailed_slot_stride") == 0) return;
            foreach (string samples in rows[0].Columns.Where(column => column.StartsWith("GeodesicBiology.", StringComparison.Ordinal) &&
                column.EndsWith("_samples", StringComparison.Ordinal)))
            {
                string marker = samples.Substring(0, samples.Length - "_samples".Length);
                string stage = rows[0].Columns.Contains(marker + "_estimated_avg_ms") ? marker + "_estimated_avg_ms" : marker + "_avg_ms";
                Metrics[stage.Replace("_avg_ms", "_ms_per_step")] = Ratio(Total(stage, row => row.Frames), Steps);
                Metrics[samples] = Total(samples, _ => 1);
            }
        }

        private double? Total(string column, Func<Row, double> weight)
        {
            if (!Rows[0].Columns.Contains(column)) return null;
            double? sum = null;
            foreach (Row row in Rows)
                if (row.Value(column) is double value) sum = (sum ?? 0) + value * weight(row);
            return sum;
        }

        private double? Mean(string column, Func<Row, double> weight) => Rows[0].Columns.Contains(column)
            ? Ratio(Total(column, weight), Rows.Where(row => row.Value(column).HasValue).Sum(weight)) : null;

        private static double? Ratio(double? numerator, double denominator) => denominator > 0 ? numerator / denominator : null;
    }

    internal sealed class Comparison
    {
        public readonly Statistics Reference, Candidate;
        public readonly string Qualification;

        public Comparison(Statistics reference, Statistics candidate, string qualification)
        {
            Reference = reference;
            Candidate = candidate;
            Qualification = qualification;
        }
    }

    public static Comparison Compare(Row[] reference, Row[] candidate, GeodesicBenchmarkWorkload workload,
        GeodesicBenchmarkSettings settings, bool smoke, bool headless = false, bool activeExperiment = false)
    {
        if (!smoke)
        {
            Comparison best = null;
            foreach (Row[] a in QualifiedSpans(reference, workload, activeExperiment))
            foreach (Row[] b in QualifiedSpans(candidate, workload, activeExperiment))
            {
                if (a[0].Start >= b[b.Length - 1].End || b[0].Start >= a[a.Length - 1].End) continue;
                Comparison match = CompareSpan(a, b, settings, false, headless, activeExperiment);
                if (match.Qualification == "matched" && (best == null ||
                    Math.Min(match.Reference.Real, match.Candidate.Real) > Math.Min(best.Reference.Real, best.Candidate.Real)))
                    best = match;
            }
            if (best != null) return best;
        }
        var all = CompareSpan(reference, candidate, settings, smoke, headless, activeExperiment);
        if (smoke || all.Qualification != "matched") return all;
        return new Comparison(all.Reference, all.Candidate, "target population or workload composition lacks a full matched interval");
    }

    private static Comparison CompareSpan(Row[] reference, Row[] candidate, GeodesicBenchmarkSettings settings, bool smoke,
        bool headless, bool activeExperiment)
    {
        double start = Math.Max(reference[0].Start, candidate[0].Start);
        double end = Math.Min(reference[reference.Length - 1].End, candidate[candidate.Length - 1].End);
        const double rounding = 0.00006;
        var a = new Statistics(reference.Where(row => row.Start >= start - rounding && row.End <= end + rounding).ToArray());
        var b = new Statistics(candidate.Where(row => row.Start >= start - rounding && row.End <= end + rounding).ToArray());
        string result;
        if (smoke) result = "smoke only";
        else if (a.Rows.Length < 3 || b.Rows.Length < 3 || Math.Min(a.Real, b.Real) < settings.minimumMeasuredRealSeconds ||
            Math.Min(a.End, b.End) < settings.targetSimulatedAge || Math.Min(a.Simulated, b.Simulated) < settings.minimumMeasuredSimulatedSeconds ||
            Math.Min(a.End, b.End) - Math.Max(a.Start, b.Start) < 0.90 * Math.Max(a.End - a.Start, b.End - b.Start))
            result = "insufficient shared simulated-age coverage or real measurement time";
        else if (EcologyDiffers(a.Metrics, b.Metrics)) result = "population or ecological composition differs";
        else if (headless && HeadlessWorkDiffers(a, b, activeExperiment)) result = "fixed-step workloads or environment publications differ";
        else result = "matched";
        return new Comparison(a, b, result);
    }

    private static bool HeadlessWorkDiffers(Statistics a, Statistics b, bool activeExperiment)
    {
        if (a.Steps != b.Steps || a.Rows.Length != b.Rows.Length || Math.Abs(a.Start - b.Start) > 0.00006 || Math.Abs(a.End - b.End) > 0.00006)
            return true;
        string[] columns = { "population_avg", "lifecycle_births", "lifecycle_deaths", "lifecycle_thermal_evaluated",
            "passive_horizontal_due_inputs", "passive_horizontal_processed_inputs", "active_senses", "active_vertical_trials",
            "chemistry_ticks", "chemistry_candidates_processed", "chemistry_nodes_processed", "end_transport_ticks", "end_thermal_integrated_seconds" };
        if (activeExperiment)
            columns = columns.Concat(Locomotions).Concat(Metabolisms).Concat(new[] {
                "active_organism_steps", "active_integration_steps", "active_habitat_observations", "active_boundary_searches",
                "active_neighbor_evaluations", "active_cell_crossings", "active_vertical_arrivals", "active_depth_rejections",
                "active_entry_repairs", "active_zero_substep_slots", "active_single_substep_slots", "active_multi_substep_slots"
            }).ToArray();
        return a.Rows.Zip(b.Rows, (reference, candidate) => columns.Any(column => reference.Value(column) != candidate.Value(column))).Any(differs => differs);
    }

    private static IEnumerable<Row[]> QualifiedSpans(Row[] rows, GeodesicBenchmarkWorkload workload, bool activeExperiment)
    {
        var current = new List<Row>();
        foreach (Row row in rows)
        {
            double population = row.Required("population_avg");
            double locomotion = Locomotions.Sum(column => row.Value(column) ?? 0);
            bool qualified = Math.Abs(population - workload.TargetPopulation) <= workload.TargetPopulation * 0.10;
            if (workload.ActiveHeavy)
            {
                qualified &= locomotion > 0 && ((row.Value("amoeboid_avg") ?? 0) + (row.Value("flagellar_avg") ?? 0)) >= locomotion * 0.60 &&
                    row.Required("active_senses") > 0 && row.Required("active_integration_steps") > 0;
                if (activeExperiment)
                    qualified &= row.Required("amoeboid_avg") >= locomotion * 0.10 && row.Required("flagellar_avg") >= locomotion * 0.10;
            }
            else if (workload.Mixed) qualified &= Metabolisms.Count(column => row.Required(column) >= population * 0.05) >= 2;
            else qualified &= locomotion > 0 && row.Value("passive_avg") >= locomotion * 0.95 &&
                row.Required("hydrogenotrophy_avg") >= population * 0.95;
            if (qualified) current.Add(row);
            else if (current.Count > 0)
            {
                yield return current.ToArray();
                current.Clear();
            }
        }
        if (current.Count > 0) yield return current.ToArray();
    }

    private static bool EcologyDiffers(SortedDictionary<string, double?> a, SortedDictionary<string, double?> b)
    {
        double populationA = a["population_avg"].GetValueOrDefault();
        double populationB = b["population_avg"].GetValueOrDefault();
        return Math.Abs(populationA - populationB) > Math.Max(populationA, populationB) * 0.05 ||
            Metabolisms.Any(column => Math.Abs(Share(a, Metabolisms, column) - Share(b, Metabolisms, column)) > 0.05) ||
            Locomotions.Any(column => Math.Abs(Share(a, Locomotions, column) - Share(b, Locomotions, column)) > 0.05) ||
            Math.Abs(a["active_locomotion_share"].GetValueOrDefault() - b["active_locomotion_share"].GetValueOrDefault()) > 0.05;
    }

    private static double Share(SortedDictionary<string, double?> metrics, string[] group, string column)
    {
        double total = group.Sum(item => metrics[item].GetValueOrDefault());
        return total > 0 ? metrics[column].GetValueOrDefault() / total : 0;
    }
}
