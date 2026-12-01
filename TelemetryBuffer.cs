using System;
using System.Collections.Generic;

namespace UT70Dashboard
{
    internal sealed class ChartSample
    {
        public readonly DateTime TimeUtc;
        public readonly float Voltage, Current, Power, Wh, Ah, Resistance, Dp, Dm;

        public ChartSample(DateTime timeUtc, float voltage, float current, float power,
            float wh, float ah, float resistance, float dp, float dm)
        {
            TimeUtc = timeUtc;
            Voltage = voltage; Current = current; Power = power;
            Wh = wh; Ah = ah; Resistance = resistance; Dp = dp; Dm = dm;
        }

        public float Value(ChartMetric metric)
        {
            return metric == ChartMetric.Current ? Current : metric == ChartMetric.Power ? Power : Voltage;
        }
    }

    internal sealed class TelemetrySnapshot
    {
        public ChartSample Latest;
        public ChartSample[] Points;
        /// <summary>按原始样本计算后压缩的移动平均曲线。</summary>
        public AveragePoint[] AveragePoints;
        /// <summary>平均曲线对应的测量指标。</summary>
        public ChartMetric AverageMetric;
        public DateTime StartUtc, EndUtc;
        public float PeakV, PeakI, PeakP;
        public long Total, Rejected, Version;
    }

    /// <summary>一个接收时刻对应的移动平均值。</summary>
    internal struct AveragePoint
    {
        /// <summary>电脑接收该批样本的时间。</summary>
        public readonly DateTime TimeUtc;
        /// <summary>该时刻以前一秒内原始样本的平均值。</summary>
        public readonly double Value;

        /// <summary>保存移动平均曲线的时间和数值。</summary>
        /// <param name="timeUtc">电脑接收样本的时间。</param>
        /// <param name="value">采用原始单位的平均值。</param>
        public AveragePoint(DateTime timeUtc, double value)
        {
            /** 保存接收时间。 */
            TimeUtc = timeUtc;
            /** 保存尚未转换单位的均值。 */
            Value = value;
        }
    }

    internal sealed class RangeStatistics
    {
        public long Count;
        public double Average;
        public float Minimum, Maximum;
        public DateTime StartUtc, EndUtc;
        /// <summary>历史压缩段跨越选区边界时，统计包含整个边界段。</summary>
        public bool IsApproximate;
        /// <summary>按实际样本顺序保存选区的电量累计信息。</summary>
        internal CounterRange Charge;
        /// <summary>按实际样本顺序保存选区的能量累计信息。</summary>
        internal CounterRange Energy;
        /// <summary>选区内可靠的累计电量，单位为安时。</summary>
        public double? ChargeAh { get { return Charge.Total; } }
        /// <summary>选区内可靠的累计能量，单位为瓦时。</summary>
        public double? EnergyWh { get { return Energy.Total; } }
    }

    /// <summary>保存可合并的设备累计读数，并检测异常或重置。</summary>
    internal struct CounterRange
    {
        /// <summary>首个实际累计读数。</summary>
        private double _first;
        /// <summary>最后一个实际累计读数。</summary>
        private double _last;
        /// <summary>首个读数所属的重置代次。</summary>
        private long _firstGeneration;
        /// <summary>最后一个读数所属的重置代次。</summary>
        private long _lastGeneration;
        /// <summary>已纳入的实际样本数。</summary>
        private long _count;
        /// <summary>是否出现无效读数、数值回退或重置。</summary>
        private bool _invalid;

        /// <summary>至少两个读数连续有效时返回首尾累计差值。</summary>
        public double? Total { get { return _count >= 2 && !_invalid ? (double?)(_last - _first) : null; } }

        /// <summary>按接收顺序加入一个设备累计读数。</summary>
        /// <param name="value">设备返回的累计电量或能量。</param>
        /// <param name="generation">该样本所属的设备重置代次。</param>
        public void Add(float value, long generation)
        {
            /** 非有限值和负累计值不能用于计算区间差值。 */
            bool valid = !Single.IsNaN(value) && !Single.IsInfinity(value) && value >= 0;
            /** 第一条样本建立区间起始读数及代次。 */
            if (_count == 0) { _first = value; _firstGeneration = generation; }
            /** 后续读数回退或跨越已知重置时，整个区间不可靠。 */
            else if (generation != _lastGeneration || value < _last) _invalid = true;
            /** 保留中间无效值，避免被后续正常读数掩盖。 */
            if (!valid) _invalid = true;
            /** 保存最新读数以检查下一条样本。 */
            _last = value;
            /** 保存最新读数的重置代次。 */
            _lastGeneration = generation;
            /** 增加实际样本数。 */
            _count++;
        }

        /// <summary>按时间顺序合并完整历史分段的累计读数。</summary>
        /// <param name="later">时间上更晚的累计读数分段。</param>
        public void Merge(CounterRange later)
        {
            /** 空分段不会改变当前累计结果。 */
            if (later._count == 0) return;
            /** 当前没有样本时直接接收后续分段。 */
            if (_count == 0) { this = later; return; }
            /** 两个分段的连接处同样需要检查重置和读数回退。 */
            if (_lastGeneration != later._firstGeneration || later._first < _last) _invalid = true;
            /** 保留后续分段内部记录的所有异常。 */
            if (later._invalid) _invalid = true;
            /** 合并后末值来自较晚分段。 */
            _last = later._last;
            /** 合并后末值所属的重置代次同样来自较晚分段。 */
            _lastGeneration = later._lastGeneration;
            /** 累计完整分段内的实际样本数。 */
            _count += later._count;
        }
    }

    /// <summary>保存单个指标的原始极值、总和及一秒均值极值。</summary>
    internal struct HistoryMetric
    {
        /// <summary>该分段内指标最低的原始样本。</summary>
        public ChartSample Minimum;
        /// <summary>该分段内指标最高的原始样本。</summary>
        public ChartSample Maximum;
        /// <summary>该分段内全部原始样本的指标总和。</summary>
        public double Sum;
        /// <summary>该分段是否已有移动均值。</summary>
        public bool HasAverage;
        /// <summary>该分段首个移动均值。</summary>
        public AveragePoint FirstAverage;
        /// <summary>该分段最后一个移动均值。</summary>
        public AveragePoint LastAverage;
        /// <summary>该分段内最低的移动均值。</summary>
        public AveragePoint MinimumAverage;
        /// <summary>该分段内最高的移动均值。</summary>
        public AveragePoint MaximumAverage;

        /// <summary>将原始样本加入指定指标的统计。</summary>
        /// <param name="sample">实际接收的原始样本。</param>
        /// <param name="value">样本中当前指标的数值。</param>
        public void AddSample(ChartSample sample, float value)
        {
            /** 第一条样本同时作为初始最小值和最大值。 */
            if (Minimum == null)
            {
                /** 同时记录第一条样本的原始引用。 */
                Minimum = Maximum = sample;
                /** 初始化极值数值供后续样本比较。 */
                MinimumValue = MaximumValue = value;
            }
            /** 更新当前指标的最小值。 */
            if (value < MinimumValue) { Minimum = sample; MinimumValue = value; }
            /** 更新当前指标的最大值。 */
            if (value > MaximumValue) { Maximum = sample; MaximumValue = value; }
            /** 累计原始数值以保留完整分段的准确平均值。 */
            Sum += value;
        }

        /// <summary>当前指标在最小值样本中的原始数值。</summary>
        public float MinimumValue;
        /// <summary>当前指标在最大值样本中的原始数值。</summary>
        public float MaximumValue;

        /// <summary>将已按原始样本计算的一秒移动均值加入分段。</summary>
        /// <param name="point">实际接收时刻对应的平均值。</param>
        public void AddAverage(AveragePoint point)
        {
            /** 第一个均值同时初始化首尾及极值。 */
            if (!HasAverage) FirstAverage = MinimumAverage = MaximumAverage = point;
            /** 后续均值只在更低时替换最小值。 */
            if (HasAverage && point.Value < MinimumAverage.Value) MinimumAverage = point;
            /** 后续均值只在更高时替换最大值。 */
            if (HasAverage && point.Value > MaximumAverage.Value) MaximumAverage = point;
            /** 记录最后一个均值以连接相邻分段。 */
            LastAverage = point;
            /** 标记该分段已有可绘制的平均值。 */
            HasAverage = true;
        }

        /// <summary>合并时间上更晚的分段，保留完整统计及曲线极值。</summary>
        /// <param name="later">相邻且更晚的指标分段。</param>
        public void Merge(HistoryMetric later)
        {
            /** 较晚分段出现更低值时保留其原始样本。 */
            if (later.MinimumValue < MinimumValue) { Minimum = later.Minimum; MinimumValue = later.MinimumValue; }
            /** 较晚分段出现更高值时保留其原始样本。 */
            if (later.MaximumValue > MaximumValue) { Maximum = later.Maximum; MaximumValue = later.MaximumValue; }
            /** 合并所有原始样本的数值总和。 */
            Sum += later.Sum;
            /** 较晚分段没有均值时不改变现有均值。 */
            if (!later.HasAverage) return;
            /** 当前分段没有均值时直接接收较晚分段的均值。 */
            if (!HasAverage)
            {
                /** 复制第一个实际存在的均值。 */
                FirstAverage = later.FirstAverage;
                /** 复制该分段的最小均值。 */
                MinimumAverage = later.MinimumAverage;
                /** 复制该分段的最大均值。 */
                MaximumAverage = later.MaximumAverage;
            }
            else
            {
                /** 在两个分段中选择更低的移动均值。 */
                if (later.MinimumAverage.Value < MinimumAverage.Value) MinimumAverage = later.MinimumAverage;
                /** 在两个分段中选择更高的移动均值。 */
                if (later.MaximumAverage.Value > MaximumAverage.Value) MaximumAverage = later.MaximumAverage;
            }
            /** 合并后曲线的末点来自较晚分段。 */
            LastAverage = later.LastAverage;
            /** 合并后存在移动均值。 */
            HasAverage = true;
        }
    }

    /// <summary>按时间顺序保存原始样本的可合并历史分段。</summary>
    internal sealed class HistoryBucket
    {
        /// <summary>该分段内第一条真实样本。</summary>
        public ChartSample First;
        /// <summary>该分段内最后一条真实样本。</summary>
        public ChartSample Last;
        /// <summary>该分段包含的有效原始样本数。</summary>
        public long Count;
        /// <summary>电压样本及其移动均值的分段统计。</summary>
        private HistoryMetric _voltage;
        /// <summary>电流样本及其移动均值的分段统计。</summary>
        private HistoryMetric _current;
        /// <summary>功率样本及其移动均值的分段统计。</summary>
        private HistoryMetric _power;
        /// <summary>该历史分段内的电量累计读数及重置状态。</summary>
        public CounterRange Charge;
        /// <summary>该历史分段内的能量累计读数及重置状态。</summary>
        public CounterRange Energy;

        /// <summary>把实际接收的样本加入当前时间分段。</summary>
        /// <param name="sample">需要累计的有效样本。</param>
        /// <param name="generation">该样本所属的设备重置代次。</param>
        public void Add(ChartSample sample, long generation)
        {
            /** 保留分段的实际开始时间。 */
            if (Count == 0) First = sample;
            /** 保留分段的实际结束时间。 */
            Last = sample;
            /** 分别统计电压、电流和功率。 */
            _voltage.AddSample(sample, sample.Voltage);
            /** 电流按设备返回的原始单位累计。 */
            _current.AddSample(sample, sample.Current);
            /** 功率同样保持原始单位。 */
            _power.AddSample(sample, sample.Power);
            /** 保存电量读数和中间可能发生的重置。 */
            Charge.Add(sample.Ah, generation);
            /** 分别保存能量读数和中间可能发生的重置。 */
            Energy.Add(sample.Wh, generation);
            /** 增加有效样本数。 */
            Count++;
        }

        /// <summary>保存一个接收时刻的三个移动平均值。</summary>
        /// <param name="timeUtc">对应的电脑接收时间。</param>
        /// <param name="voltage">最近一秒的电压平均值。</param>
        /// <param name="current">最近一秒的电流平均值。</param>
        /// <param name="power">最近一秒的功率平均值。</param>
        public void AddAverage(DateTime timeUtc, double voltage, double current, double power)
        {
            /** 保存电压平均值。 */
            _voltage.AddAverage(new AveragePoint(timeUtc, voltage));
            /** 保存电流平均值。 */
            _current.AddAverage(new AveragePoint(timeUtc, current));
            /** 保存功率平均值。 */
            _power.AddAverage(new AveragePoint(timeUtc, power));
        }

        /// <summary>将时间上更晚的相邻历史分段合并到当前分段。</summary>
        /// <param name="later">需要合并的较晚分段。</param>
        public void Merge(HistoryBucket later)
        {
            /** 保留合并后最后一条实际样本。 */
            Last = later.Last;
            /** 合并原始样本数量。 */
            Count += later.Count;
            /** 合并电压的极值、总和及平均线。 */
            _voltage.Merge(later._voltage);
            /** 合并电流的极值、总和及平均线。 */
            _current.Merge(later._current);
            /** 合并功率的极值、总和及平均线。 */
            _power.Merge(later._power);
            /** 合并电量的首尾读数与异常状态。 */
            Charge.Merge(later.Charge);
            /** 合并能量的首尾读数与异常状态。 */
            Energy.Merge(later.Energy);
        }

        /// <summary>读取指定指标的历史统计。</summary>
        /// <param name="metric">当前图表使用的测量指标。</param>
        /// <returns>该指标的分段统计。</returns>
        public HistoryMetric Metric(ChartMetric metric)
        {
            /** 按当前曲线选择对应的统计。 */
            return metric == ChartMetric.Current ? _current : metric == ChartMetric.Power ? _power : _voltage;
        }
    }

    /// <summary>按绘图预算收集历史样本并保留每个绘图分段的极值。</summary>
    internal sealed class HistoryCurveBuilder
    {
        /// <summary>图表实际显示的开始时间。</summary>
        private readonly DateTime _start;
        /// <summary>图表实际显示的结束时间。</summary>
        private readonly DateTime _end;
        /// <summary>当前曲线使用的指标。</summary>
        private readonly ChartMetric _metric;
        /// <summary>可使用的绘图分段数量。</summary>
        private readonly int _bins;
        /// <summary>每个绘图分段对应的时间长度。</summary>
        private readonly double _ticksPerBin;
        /// <summary>最终的绘图样本。</summary>
        private readonly List<ChartSample> _points;
        /// <summary>正在处理的绘图分段编号。</summary>
        private int _currentBin = -1;
        /// <summary>当前绘图分段内的最小样本。</summary>
        private ChartSample _minimum;
        /// <summary>当前绘图分段内的最大样本。</summary>
        private ChartSample _maximum;
        /// <summary>最后一个有效的绘图样本。</summary>
        private ChartSample _last;

        /// <summary>创建受点数预算约束的历史曲线收集器。</summary>
        /// <param name="start">可见时间窗口的起点。</param>
        /// <param name="end">可见时间窗口的终点。</param>
        /// <param name="metric">需要绘制的测量指标。</param>
        /// <param name="budget">允许输出的最大点数。</param>
        public HistoryCurveBuilder(DateTime start, DateTime end, ChartMetric metric, int budget)
        {
            /** 保存可见时间边界。 */
            _start = start;
            /** 保存可见时间终点。 */
            _end = end;
            /** 保存需要比较的指标。 */
            _metric = metric;
            /** 每个分段最多输出两个极值。 */
            _bins = (budget - 2) / 2;
            /** 用浮点数计算分段宽度以兼容很短的窗口。 */
            _ticksPerBin = Math.Max(1, (end - start).Ticks) / (double)_bins;
            /** 限制输出集合的初始容量。 */
            _points = new List<ChartSample>(budget);
        }

        /// <summary>按时间顺序加入历史分段中的首尾样本和极值。</summary>
        /// <param name="bucket">需要加入的历史分段。</param>
        /// <param name="metric">分段内当前指标的统计。</param>
        public void AddBucket(HistoryBucket bucket, HistoryMetric metric)
        {
            /** 第一条原始样本保证分段连接到真实起点。 */
            Add(bucket.First);
            /** 按时间顺序保留两个极值。 */
            Add(metric.Minimum.TimeUtc <= metric.Maximum.TimeUtc ? metric.Minimum : metric.Maximum);
            /** 再加入较晚的极值。 */
            Add(metric.Minimum.TimeUtc <= metric.Maximum.TimeUtc ? metric.Maximum : metric.Minimum);
            /** 最后一条原始样本保证连接到真实终点。 */
            Add(bucket.Last);
        }

        /// <summary>加入一个实际采集的样本。</summary>
        /// <param name="sample">待加入的原始样本。</param>
        private void Add(ChartSample sample)
        {
            /** 窗口外的样本不能绘制在可见区域。 */
            if (sample.TimeUtc < _start || sample.TimeUtc > _end) return;
            /** 将采样时间映射到绘图分段。 */
            double position = (sample.TimeUtc - _start).Ticks / _ticksPerBin;
            /** 限制窗口边界处的分段编号。 */
            int bin = position >= _bins ? _bins - 1 : position <= 0 ? 0 : (int)position;
            /** 切换分段时先输出前一段的极值。 */
            if (bin != _currentBin)
            {
                /** 第一个可见样本始终保留。 */
                if (_currentBin < 0) AddUnique(sample);
                /** 后续分段先输出上一段。 */
                else Flush();
                /** 开始新的绘图分段。 */
                _currentBin = bin;
                /** 以当前样本初始化极值。 */
                _minimum = _maximum = sample;
            }
            else
            {
                /** 保存当前分段的最低原始值。 */
                if (sample.Value(_metric) < _minimum.Value(_metric)) _minimum = sample;
                /** 保存当前分段的最高原始值。 */
                if (sample.Value(_metric) > _maximum.Value(_metric)) _maximum = sample;
            }
            /** 跟踪最后一个可见的原始样本。 */
            _last = sample;
        }

        /// <summary>按接收时间输出当前分段的两个极值。</summary>
        private void Flush()
        {
            /** 先输出较早出现的极值。 */
            AddUnique(_minimum.TimeUtc <= _maximum.TimeUtc ? _minimum : _maximum);
            /** 再输出较晚出现的极值。 */
            AddUnique(_minimum.TimeUtc <= _maximum.TimeUtc ? _maximum : _minimum);
        }

        /// <summary>避免连续输出相同的原始样本。</summary>
        /// <param name="sample">需要追加的实际样本。</param>
        private void AddUnique(ChartSample sample)
        {
            /** 仅在样本与上一点不同时追加。 */
            if (_points.Count == 0 || !Object.ReferenceEquals(_points[_points.Count - 1], sample)) _points.Add(sample);
        }

        /// <summary>完成最后一个分段并返回压缩曲线。</summary>
        /// <returns>按时间排列且不超过预算的原始样本。</returns>
        public ChartSample[] Finish()
        {
            /** 有可见数据时保留最后一个分段和末点。 */
            if (_currentBin >= 0) { Flush(); AddUnique(_last); }
            /** 返回独立数组供界面绘制。 */
            return _points.ToArray();
        }
    }

    /// <summary>按绘图预算收集由原始样本计算的一秒移动平均曲线。</summary>
    internal sealed class HistoryAverageBuilder
    {
        /// <summary>可见时间窗口的起点。</summary>
        private readonly DateTime _start;
        /// <summary>可见时间窗口的终点。</summary>
        private readonly DateTime _end;
        /// <summary>可使用的绘图分段数量。</summary>
        private readonly int _bins;
        /// <summary>每个绘图分段对应的时间长度。</summary>
        private readonly double _ticksPerBin;
        /// <summary>最终的移动平均曲线点。</summary>
        private readonly List<AveragePoint> _points;
        /// <summary>正在处理的绘图分段编号。</summary>
        private int _currentBin = -1;
        /// <summary>当前绘图分段中的最小均值。</summary>
        private AveragePoint _minimum;
        /// <summary>当前绘图分段中的最大均值。</summary>
        private AveragePoint _maximum;
        /// <summary>最后一个可见的移动均值。</summary>
        private AveragePoint _last;

        /// <summary>创建受点数预算约束的移动平均曲线收集器。</summary>
        /// <param name="start">可见时间窗口的起点。</param>
        /// <param name="end">可见时间窗口的终点。</param>
        /// <param name="budget">允许输出的最大点数。</param>
        public HistoryAverageBuilder(DateTime start, DateTime end, int budget)
        {
            /** 保存可见时间起点。 */
            _start = start;
            /** 保存可见时间终点。 */
            _end = end;
            /** 每个分段最多输出两个均值极值。 */
            _bins = (budget - 2) / 2;
            /** 计算每个分段对应的时间长度。 */
            _ticksPerBin = Math.Max(1, (end - start).Ticks) / (double)_bins;
            /** 限制结果集合的初始容量。 */
            _points = new List<AveragePoint>(budget);
        }

        /// <summary>按时间顺序加入历史分段内的均值首尾及极值。</summary>
        /// <param name="metric">当前指标的分段统计。</param>
        public void AddBucket(HistoryMetric metric)
        {
            /** 没有移动均值的分段无需处理。 */
            if (!metric.HasAverage) return;
            /** 保留该分段首个真实均值。 */
            Add(metric.FirstAverage);
            /** 先加入时间较早的均值极值。 */
            Add(metric.MinimumAverage.TimeUtc <= metric.MaximumAverage.TimeUtc ? metric.MinimumAverage : metric.MaximumAverage);
            /** 再加入时间较晚的均值极值。 */
            Add(metric.MinimumAverage.TimeUtc <= metric.MaximumAverage.TimeUtc ? metric.MaximumAverage : metric.MinimumAverage);
            /** 保留该分段最后一个真实均值。 */
            Add(metric.LastAverage);
        }

        /// <summary>加入一个实际接收时刻对应的移动均值。</summary>
        /// <param name="point">待加入的移动平均值。</param>
        public void Add(AveragePoint point)
        {
            /** 不绘制可见窗口之外的均值。 */
            if (point.TimeUtc < _start || point.TimeUtc > _end) return;
            /** 根据时间映射到绘图分段。 */
            double position = (point.TimeUtc - _start).Ticks / _ticksPerBin;
            /** 限制窗口边界处的分段编号。 */
            int bin = position >= _bins ? _bins - 1 : position <= 0 ? 0 : (int)position;
            /** 新分段开始前输出上一段的均值极值。 */
            if (bin != _currentBin)
            {
                /** 保留第一个可见均值。 */
                if (_currentBin < 0) AddUnique(point);
                /** 后续分段先输出上一段。 */
                else Flush();
                /** 记录新的分段编号。 */
                _currentBin = bin;
                /** 使用当前均值初始化分段极值。 */
                _minimum = _maximum = point;
            }
            else
            {
                /** 保留当前分段的最低均值。 */
                if (point.Value < _minimum.Value) _minimum = point;
                /** 保留当前分段的最高均值。 */
                if (point.Value > _maximum.Value) _maximum = point;
            }
            /** 保存曲线最后一个可见均值。 */
            _last = point;
        }

        /// <summary>按接收时间输出当前分段的均值极值。</summary>
        private void Flush()
        {
            /** 先输出时间较早的极值。 */
            AddUnique(_minimum.TimeUtc <= _maximum.TimeUtc ? _minimum : _maximum);
            /** 再输出时间较晚的极值。 */
            AddUnique(_minimum.TimeUtc <= _maximum.TimeUtc ? _maximum : _minimum);
        }

        /// <summary>避免连续输出相同接收时间的均值。</summary>
        /// <param name="point">需要追加的均值。</param>
        private void AddUnique(AveragePoint point)
        {
            /** 相同时间只保留一个平均点。 */
            if (_points.Count == 0 || _points[_points.Count - 1].TimeUtc != point.TimeUtc) _points.Add(point);
        }

        /// <summary>完成最后一个分段并返回移动平均曲线。</summary>
        /// <returns>按时间排列且不超过预算的均值点。</returns>
        public AveragePoint[] Finish()
        {
            /** 有可见数据时保留最后一个分段和末点。 */
            if (_currentBin >= 0) { Flush(); AddUnique(_last); }
            /** 返回独立数组供界面绘制。 */
            return _points.ToArray();
        }
    }

    internal sealed class TelemetryBuffer
    {
        // 固定容量保留近期原始样本，较早历史另行分层压缩。
        internal const int Capacity = 65536;
        /// <summary>每层最多保留的历史分段数，较旧分段逐层合并。</summary>
        internal const int HistoryLevelCapacity = 2048;
        private readonly ChartSample[] _ring = new ChartSample[Capacity];
        /// <summary>与近期原始样本对应的设备累计值重置代次。</summary>
        private readonly long[] _counterGenerations = new long[Capacity];
        private readonly object _gate = new object();
        /// <summary>记录程序发出的累计值重置操作。</summary>
        private long _counterGeneration;
        /// <summary>按时间跨度分层保存整次测量的压缩历史。</summary>
        private readonly List<Queue<HistoryBucket>> _history = new List<Queue<HistoryBucket>>
        {
            /** 第一层记录每个有数据的接收秒。 */
            new Queue<HistoryBucket>()
        };
        /// <summary>最近一秒的已完成接收时刻，用于计算原始样本移动均值。</summary>
        private readonly Queue<MovingGroup> _movingGroups = new Queue<MovingGroup>();
        /// <summary>当前正在写入的历史分段。</summary>
        private HistoryBucket _activeBucket;
        /// <summary>当前历史分段对应的接收秒。</summary>
        private long _activeSecond;
        /// <summary>尚未结束的同一接收时刻的样本。</summary>
        private MovingGroup _pendingGroup;
        /// <summary>是否存在尚未结束的接收时刻。</summary>
        private bool _hasPendingGroup;
        /// <summary>已完成接收时刻中仍在一秒窗口内的样本数。</summary>
        private long _movingCount;
        /// <summary>一秒窗口内已完成接收时刻的电压总和。</summary>
        private double _movingVoltage;
        /// <summary>一秒窗口内已完成接收时刻的电流总和。</summary>
        private double _movingCurrent;
        /// <summary>一秒窗口内已完成接收时刻的功率总和。</summary>
        private double _movingPower;
        /// <summary>近期原始缓冲是否丢弃过样本。</summary>
        private bool _hasDiscardedRaw;
        /// <summary>首次被近期缓冲淘汰的样本时间。</summary>
        private DateTime _firstDiscardedRaw;
        /// <summary>最近一次丢弃的原始样本的接收时间。</summary>
        private DateTime _discardedRawThrough;
        private int _start, _count;
        private long _total, _rejected, _version;
        private float _peakV, _peakI, _peakP;
        private ChartSample _latest;

        /// <summary>一个相同接收时间内的原始样本总和。</summary>
        private struct MovingGroup
        {
            /// <summary>该批原始样本的电脑接收时间。</summary>
            public DateTime TimeUtc;
            /// <summary>该批原始样本所属的历史分段。</summary>
            public HistoryBucket Bucket;
            /// <summary>该批有效原始样本数量。</summary>
            public long Count;
            /// <summary>该批原始电压总和。</summary>
            public double Voltage;
            /// <summary>该批原始电流总和。</summary>
            public double Current;
            /// <summary>该批原始功率总和。</summary>
            public double Power;
        }

        public long Version { get { lock (_gate) return _version; } }
        public long Total { get { lock (_gate) return _total; } }

        public void Append(ChartSample[] samples)
        {
            lock (_gate)
            {
                foreach (ChartSample received in samples)
                {
                    /** 使用局部引用处理并发回调可能产生的时间倒序。 */
                    ChartSample sample = received;
                    if (sample == null || !Finite(sample.Voltage) || !Finite(sample.Current) || !Finite(sample.Power))
                    {
                        _rejected++; _version++;
                        continue;
                    }
                    /** 接收回调发生交错时，保持历史与移动窗口的时间顺序。 */
                    if (_latest != null && sample.TimeUtc < _latest.TimeUtc)
                        sample = new ChartSample(_latest.TimeUtc, sample.Voltage, sample.Current, sample.Power,
                            sample.Wh, sample.Ah, sample.Resistance, sample.Dp, sample.Dm);
                    if (_total == 0)
                    {
                        _peakV = sample.Voltage; _peakI = sample.Current; _peakP = sample.Power;
                    }
                    _peakV = Math.Max(_peakV, sample.Voltage);
                    _peakI = Math.Max(_peakI, sample.Current);
                    _peakP = Math.Max(_peakP, sample.Power);
                    /** 原始样本淘汰前先加入可合并的会话历史。 */
                    AppendHistory(sample);
                    if (_count == Capacity)
                    {
                        /** 记录被容量限制淘汰的原始时间边界。 */
                        RememberDiscardedRaw(At(0));
                        _ring[_start] = null;
                        _start = (_start + 1) % Capacity;
                        _count--;
                    }
                    _ring[(_start + _count) % Capacity] = sample;
                    /** 将该样本与当前设备重置代次一同保存。 */
                    _counterGenerations[(_start + _count) % Capacity] = _counterGeneration;
                    _count++;
                    _latest = sample;
                    _total++; _version++;
                    DateTime cutoff = sample.TimeUtc.AddSeconds(-60);
                    while (_count > 1 && At(0).TimeUtc < cutoff)
                    {
                        /** 历史统计仍保留这些已压缩的原始样本。 */
                        RememberDiscardedRaw(At(0));
                        _ring[_start] = null;
                        _start = (_start + 1) % Capacity;
                        _count--;
                    }
                }
            }
        }

        /// <summary>记录原始缓冲最近一次淘汰的样本时间。</summary>
        /// <param name="sample">即将从近期原始缓冲移除的样本。</param>
        private void RememberDiscardedRaw(ChartSample sample)
        {
            /** 保存最早淘汰时间，以区分同一时刻的容量淘汰。 */
            if (!_hasDiscardedRaw) _firstDiscardedRaw = sample.TimeUtc;
            /** 标记原始缓冲不再覆盖完整会话。 */
            _hasDiscardedRaw = true;
            /** 保存包含重复时间戳在内的淘汰边界。 */
            _discardedRawThrough = sample.TimeUtc;
        }

        /// <summary>把有效样本加入分层历史及一秒移动平均窗口。</summary>
        /// <param name="sample">需要保存的原始样本。</param>
        private void AppendHistory(ChartSample sample)
        {
            /** 时间变化时先结算前一个完整接收批次。 */
            if (_hasPendingGroup && sample.TimeUtc != _pendingGroup.TimeUtc) FinishPendingGroup();
            /** 每个有数据的接收秒建立一个基础历史分段。 */
            long second = sample.TimeUtc.Ticks / TimeSpan.TicksPerSecond;
            /** 进入新的一秒时追加分段并逐层合并较旧历史。 */
            if (_activeBucket == null || _activeSecond != second)
            {
                /** 创建只包含实际采样数据的分段。 */
                _activeBucket = new HistoryBucket();
                /** 记录该分段对应的接收秒。 */
                _activeSecond = second;
                /** 通过分层合并限制长期运行的内存占用。 */
                AddHistoryBucket(_activeBucket);
            }
            /** 保存原始样本的首尾、极值、数量和数值总和。 */
            _activeBucket.Add(sample, _counterGeneration);
            /** 新接收时刻开始前移除超过一秒的旧批次。 */
            if (!_hasPendingGroup)
            {
                /** 更新一秒滑动窗口。 */
                ExpireMovingGroups(sample.TimeUtc);
                /** 初始化当前接收时刻的累计信息。 */
                _pendingGroup = new MovingGroup { TimeUtc = sample.TimeUtc, Bucket = _activeBucket };
                /** 接收时刻可能跨多次调用，因此延迟结算。 */
                _hasPendingGroup = true;
            }
            /** 同一接收时刻的全部有效样本具有相同权重。 */
            _pendingGroup.Count++;
            /** 按原始单位累计电压。 */
            _pendingGroup.Voltage += sample.Voltage;
            /** 按原始单位累计电流。 */
            _pendingGroup.Current += sample.Current;
            /** 按原始单位累计功率。 */
            _pendingGroup.Power += sample.Power;
        }

        /// <summary>追加基础历史分段，并递归合并每层最旧的两个分段。</summary>
        /// <param name="bucket">新产生的基础历史分段。</param>
        private void AddHistoryBucket(HistoryBucket bucket)
        {
            /** 新分段首先进入精度最高的第一层。 */
            _history[0].Enqueue(bucket);
            /** 逐层检查历史分段数量。 */
            for (int level = 0; level < _history.Count; level++)
            {
                /** 当前层未超出上限时无需继续合并。 */
                if (_history[level].Count <= HistoryLevelCapacity) break;
                /** 提取当前层最早的两个相邻分段。 */
                HistoryBucket older = _history[level].Dequeue();
                /** 读取时间上紧随其后的分段。 */
                HistoryBucket later = _history[level].Dequeue();
                /** 合并后仍保留完整样本总数、总和和各指标极值。 */
                older.Merge(later);
                /** 首次进入更高层时创建对应队列。 */
                if (level + 1 == _history.Count) _history.Add(new Queue<HistoryBucket>());
                /** 将合并后的分段追加到更高层的末尾。 */
                _history[level + 1].Enqueue(older);
            }
        }

        /// <summary>结算上一个完整接收时刻的一秒移动平均值。</summary>
        private void FinishPendingGroup()
        {
            /** 当前一秒窗口包含旧批次以及本批的全部原始样本。 */
            double count = _movingCount + _pendingGroup.Count;
            /** 将三个指标的原始样本平均值写入对应历史分段。 */
            _pendingGroup.Bucket.AddAverage(_pendingGroup.TimeUtc,
                (_movingVoltage + _pendingGroup.Voltage) / count,
                (_movingCurrent + _pendingGroup.Current) / count,
                (_movingPower + _pendingGroup.Power) / count);
            /** 已完成批次参与后续接收时刻的移动平均计算。 */
            _movingGroups.Enqueue(_pendingGroup);
            /** 累计已完成批次的样本数。 */
            _movingCount += _pendingGroup.Count;
            /** 累计已完成批次的电压。 */
            _movingVoltage += _pendingGroup.Voltage;
            /** 累计已完成批次的电流。 */
            _movingCurrent += _pendingGroup.Current;
            /** 累计已完成批次的功率。 */
            _movingPower += _pendingGroup.Power;
            /** 确保异常高的接收时刻频率也不会无限增长内存。 */
            while (_movingGroups.Count > Capacity) RemoveOldestMovingGroup();
            /** 等待新接收时刻初始化。 */
            _hasPendingGroup = false;
        }

        /// <summary>移除不属于新接收时刻之前一秒窗口的旧批次。</summary>
        /// <param name="timeUtc">新样本的接收时间。</param>
        private void ExpireMovingGroups(DateTime timeUtc)
        {
            /** 恰好一秒以前的批次不属于移动窗口。 */
            long cutoff = timeUtc.Ticks - TimeSpan.TicksPerSecond;
            /** 有序移除所有已经过期的接收批次。 */
            while (_movingGroups.Count > 0 && _movingGroups.Peek().TimeUtc.Ticks <= cutoff)
                RemoveOldestMovingGroup();
        }

        /// <summary>从移动窗口移除最早的一个完整接收批次。</summary>
        private void RemoveOldestMovingGroup()
        {
            /** 读取并移除最早的批次。 */
            MovingGroup group = _movingGroups.Dequeue();
            /** 从窗口数量中减去该批原始样本。 */
            _movingCount -= group.Count;
            /** 从电压总和中减去该批原始样本。 */
            _movingVoltage -= group.Voltage;
            /** 从电流总和中减去该批原始样本。 */
            _movingCurrent -= group.Current;
            /** 从功率总和中减去该批原始样本。 */
            _movingPower -= group.Power;
        }

        /// <summary>在发送设备清零命令前标记累计值可能发生重置。</summary>
        public void MarkCounterReset()
        {
            /** 与接收样本使用同一把锁，保证重置前后的样本顺序。 */
            lock (_gate) _counterGeneration++;
        }

        public void ResetPeaks()
        {
            lock (_gate)
            {
                _peakV = _latest == null ? 0 : _latest.Voltage;
                _peakI = _latest == null ? 0 : _latest.Current;
                _peakP = _latest == null ? 0 : _latest.Power;
                _version++;
            }
        }

        public RangeStatistics CalculateRangeStatistics(DateTime startUtc, DateTime endUtc, ChartMetric metric)
        {
            if (endUtc < startUtc)
            {
                DateTime swap = startUtc;
                startUtc = endUtc;
                endUtc = swap;
            }

            lock (_gate)
            {
                RangeStatistics result = new RangeStatistics
                {
                    StartUtc = startUtc,
                    EndUtc = endUtc,
                    Minimum = Single.PositiveInfinity,
                    Maximum = Single.NegativeInfinity
                };
                double sum = 0;
                /** 近期原始数据完整覆盖选区时，直接逐样本精确统计。 */
                if (!_hasDiscardedRaw || startUtc > _discardedRawThrough)
                {
                    /** 只使用落入所选时间范围的原始样本。 */
                    AccumulateRawRange(result, ref sum, startUtc, endUtc, metric);
                }
                else
                {
                    /** 从最旧到最新遍历已压缩的会话历史。 */
                    for (int level = _history.Count - 1; level >= 0; level--)
                    {
                        /** 同层历史分段始终按接收时间排列。 */
                        foreach (HistoryBucket bucket in _history[level])
                        {
                            /** 完全位于选区外的分段无需统计。 */
                            if (bucket.Last.TimeUtc < startUtc || bucket.First.TimeUtc > endUtc) continue;
                            /** 判断选区是否完整覆盖该分段的全部原始样本。 */
                            bool complete = bucket.First.TimeUtc >= startUtc && bucket.Last.TimeUtc <= endUtc;
                            /** 边界分段仍在近期原始缓冲中时可精确计算。 */
                            bool hasRaw = !_hasDiscardedRaw || bucket.First.TimeUtc > _discardedRawThrough;
                            /** 原始边界可用时只统计实际选中的样本。 */
                            if (!complete && hasRaw)
                            {
                                /** 将原始样本范围限制在当前分段。 */
                                DateTime first = startUtc > bucket.First.TimeUtc ? startUtc : bucket.First.TimeUtc;
                                /** 同时限制分段末尾，避免重复统计。 */
                                DateTime last = endUtc < bucket.Last.TimeUtc ? endUtc : bucket.Last.TimeUtc;
                                /** 使用完整原始样本精确计算边界。 */
                                AccumulateRawRange(result, ref sum, first, last, metric);
                                /** 继续处理其他历史分段。 */
                                continue;
                            }
                            /** 读取当前指标的原始统计总和及极值。 */
                            HistoryMetric values = bucket.Metric(metric);
                            /** 整段统计保留全部原始样本的准确总和。 */
                            sum += values.Sum;
                            /** 累计该分段的真实样本数。 */
                            result.Count += bucket.Count;
                            /** 累计该分段内的真实最小值。 */
                            result.Minimum = Math.Min(result.Minimum, values.MinimumValue);
                            /** 累计该分段内的真实最大值。 */
                            result.Maximum = Math.Max(result.Maximum, values.MaximumValue);
                            /** 合并完整分段内的电量和重置状态。 */
                            result.Charge.Merge(bucket.Charge);
                            /** 合并完整分段内的能量和重置状态。 */
                            result.Energy.Merge(bucket.Energy);
                            /** 已压缩的部分边界只能按整个分段统计。 */
                            if (!complete) result.IsApproximate = true;
                        }
                    }
                }
                if (result.Count > 0) result.Average = sum / result.Count;
                else result.Minimum = result.Maximum = 0;
                return result;
            }
        }

        /// <summary>使用近期原始样本精确累计指定时间范围。</summary>
        /// <param name="result">需要更新的选区统计。</param>
        /// <param name="sum">需要更新的原始数值总和。</param>
        /// <param name="startUtc">包含在统计内的起始时间。</param>
        /// <param name="endUtc">包含在统计内的结束时间。</param>
        /// <param name="metric">需要统计的测量指标。</param>
        private void AccumulateRawRange(RangeStatistics result, ref double sum,
            DateTime startUtc, DateTime endUtc, ChartMetric metric)
        {
            /** 顺序检查仍保留的原始样本。 */
            for (int index = 0; index < _count; index++)
            {
                /** 读取当前原始样本。 */
                ChartSample sample = At(index);
                /** 忽略选区起点以前的样本。 */
                if (sample.TimeUtc < startUtc) continue;
                /** 样本按时间排列，超过终点后可以停止。 */
                if (sample.TimeUtc > endUtc) break;
                /** 获取当前指标的原始数值。 */
                float value = sample.Value(metric);
                /** 将原始数值加入总和。 */
                sum += value;
                /** 更新选区中的真实最小值。 */
                result.Minimum = Math.Min(result.Minimum, value);
                /** 更新选区中的真实最大值。 */
                result.Maximum = Math.Max(result.Maximum, value);
                /** 获取与该原始样本对应的累计值重置代次。 */
                long generation = _counterGenerations[(_start + index) % Capacity];
                /** 按样本顺序检查电量累计值。 */
                result.Charge.Add(sample.Ah, generation);
                /** 按样本顺序检查能量累计值。 */
                result.Energy.Add(sample.Wh, generation);
                /** 增加实际落在选区内的样本数。 */
                result.Count++;
            }
        }

        /// <summary>获取指定时间窗口的原始曲线及可选的移动平均曲线。</summary>
        /// <param name="endUtc">显示窗口的结束时间。</param>
        /// <param name="windowTicks">显示窗口的时间长度。</param>
        /// <param name="metric">当前选择的电压、电流或功率。</param>
        /// <param name="budget">各条曲线允许绘制的最大点数。</param>
        /// <param name="includeAverage">是否计算最近一秒的移动平均线。</param>
        /// <returns>包含测量状态和压缩曲线的快照。</returns>
        public TelemetrySnapshot Capture(DateTime endUtc, long windowTicks, ChartMetric metric, int budget,
            bool includeAverage = true)
        {
            lock (_gate)
            {
            long startTicks = windowTicks >= endUtc.Ticks ? 0 : endUtc.Ticks - Math.Max(1, windowTicks);
            DateTime startUtc = new DateTime(startTicks, endUtc.Kind);
                TelemetrySnapshot snapshot = new TelemetrySnapshot
                {
                    Latest = _latest, PeakV = _peakV, PeakI = _peakI, PeakP = _peakP,
                    Total = _total, Rejected = _rejected, Version = _version,
                    StartUtc = startUtc, EndUtc = endUtc
                };
                /** 长窗口或已离开原始缓冲的区间从分层历史生成曲线。 */
                if (windowTicks > 60L * TimeSpan.TicksPerSecond ||
                    (_hasDiscardedRaw && _count > 0 && startUtc <= _discardedRawThrough &&
                     _firstDiscardedRaw < At(0).TimeUtc))
                    return CaptureHistory(snapshot, metric, Math.Max(8, budget), includeAverage);
                int first = 0;
                while (first < _count && At(first).TimeUtc < startUtc) first++;
                /** 确定包含结束时间的最后一个原始样本之后的位置。 */
                int end = first;
                /** 不允许区间结束后的样本参与绘制或均值计算。 */
                while (end < _count && At(end).TimeUtc <= endUtc) end++;
                budget = Math.Max(8, budget);
                List<ChartSample> points = new List<ChartSample>(Math.Min(budget, end - first));
                if (end - first <= budget)
                {
                    for (int i = first; i < end; i++) points.Add(At(i));
                }
                else
                {
                    // 每个时间分桶保留最小、最大值，防止等间隔抽点遗漏尖峰。
                    int bins = (budget - 2) / 2;
                    int currentBin = -1, minIndex = -1, maxIndex = -1;
                    double ticksPerBin = Math.Max(1, (endUtc - startUtc).Ticks) / (double)bins;
                    AddUnique(points, At(first));
                    for (int i = first; i < end; i++)
                    {
                        ChartSample sample = At(i);
                        int bin = Math.Min(bins - 1, Math.Max(0, (int)((sample.TimeUtc - startUtc).Ticks / ticksPerBin)));
                        if (bin != currentBin)
                        {
                            FlushExtrema(points, minIndex, maxIndex);
                            currentBin = bin; minIndex = maxIndex = i;
                        }
                        else
                        {
                            if (sample.Value(metric) < At(minIndex).Value(metric)) minIndex = i;
                            if (sample.Value(metric) > At(maxIndex).Value(metric)) maxIndex = i;
                        }
                    }
                    FlushExtrema(points, minIndex, maxIndex);
                    AddUnique(points, At(end - 1));
                }
                snapshot.Points = points.ToArray();
                /** 在完整样本上计算均值后再压缩，避免尖峰抽样改变平均值。 */
                snapshot.AveragePoints = includeAverage
                    ? CaptureAverage(startUtc, endUtc, metric, budget, first, end)
                    : new AveragePoint[0];
                /** 标记均值所属指标，切换曲线时避免短暂显示旧指标。 */
                snapshot.AverageMetric = metric;
                return snapshot;
            }
        }

        /// <summary>从分层历史生成当前时间窗口的曲线和移动均值。</summary>
        /// <param name="snapshot">包含当前测量状态和时间窗口的快照。</param>
        /// <param name="metric">需要绘制的测量指标。</param>
        /// <param name="budget">每条曲线允许输出的最大点数。</param>
        /// <param name="includeAverage">是否同时输出移动平均曲线。</param>
        /// <returns>包含历史曲线及测量状态的快照。</returns>
        private TelemetrySnapshot CaptureHistory(TelemetrySnapshot snapshot, ChartMetric metric,
            int budget, bool includeAverage)
        {
            /** 创建保留绘图分段极值的原始曲线收集器。 */
            HistoryCurveBuilder curve = new HistoryCurveBuilder(snapshot.StartUtc, snapshot.EndUtc, metric, budget);
            /** 按需创建移动平均曲线收集器。 */
            HistoryAverageBuilder average = includeAverage
                ? new HistoryAverageBuilder(snapshot.StartUtc, snapshot.EndUtc, budget) : null;
            /** 高层保存更早历史，因此倒序遍历各层。 */
            for (int level = _history.Count - 1; level >= 0; level--)
            {
                /** 每层内部保持接收时间顺序。 */
                foreach (HistoryBucket bucket in _history[level])
                {
                    /** 位于可见窗口之外的分段无需参与绘制。 */
                    if (bucket.Last.TimeUtc < snapshot.StartUtc || bucket.First.TimeUtc > snapshot.EndUtc) continue;
                    /** 获取当前指标的真实极值和移动均值。 */
                    HistoryMetric values = bucket.Metric(metric);
                    /** 将首尾及极值按时间顺序加入曲线。 */
                    curve.AddBucket(bucket, values);
                    /** 开启平均线时加入同一指标的历史均值。 */
                    if (average != null) average.AddBucket(values);
                }
            }
            /** 最新接收时刻尚未结束，使用当前全部原始样本计算其均值。 */
            if (average != null && _hasPendingGroup)
            {
                /** 统计最近一秒内的有效样本数。 */
                double count = _movingCount + _pendingGroup.Count;
                /** 根据所选指标取得滑动窗口中的原始总和。 */
                double sum = metric == ChartMetric.Current ? _movingCurrent + _pendingGroup.Current :
                    metric == ChartMetric.Power ? _movingPower + _pendingGroup.Power :
                    _movingVoltage + _pendingGroup.Voltage;
                /** 将最新时刻的实际移动均值追加到曲线末尾。 */
                average.Add(new AveragePoint(_pendingGroup.TimeUtc, sum / count));
            }
            /** 结束原始曲线收集并保存快照。 */
            snapshot.Points = curve.Finish();
            /** 未开启平均线时不生成多余绘图点。 */
            snapshot.AveragePoints = average == null ? new AveragePoint[0] : average.Finish();
            /** 标记平均线所属的指标。 */
            snapshot.AverageMetric = metric;
            /** 返回保留完整时间窗口的快照。 */
            return snapshot;
        }

        /// <summary>计算每个接收时刻最近一秒内样本的移动平均值。</summary>
        /// <param name="startUtc">曲线可见区域的起点。</param>
        /// <param name="endUtc">曲线可见区域的终点。</param>
        /// <param name="metric">需要计算的电压、电流或功率。</param>
        /// <param name="budget">曲线允许绘制的最大点数。</param>
        /// <param name="first">首个可见原始样本的索引。</param>
        /// <param name="end">最后一个可见原始样本之后的索引。</param>
        /// <returns>按时间顺序压缩的平均曲线点。</returns>
        private AveragePoint[] CaptureAverage(DateTime startUtc, DateTime endUtc, ChartMetric metric, int budget,
            int first, int end)
        {
            /** 没有可见样本时无需计算或绘制平均线。 */
            if (first >= end) return new AveragePoint[0];
            /** 从可见区之前最多一秒的样本开始累计。 */
            int index = first;
            /** 负数也可安全表示早于 DateTime 起点的时间边界。 */
            long earliestTicks = startUtc.Ticks - TimeSpan.TicksPerSecond;
            /** 包含首个可见点可能依赖的历史样本。 */
            while (index > 0 && At(index - 1).TimeUtc.Ticks > earliestTicks) index--;
            /** 移动窗口的首个样本索引。 */
            int oldest = index;
            /** 使用双精度累积原始数值。 */
            double sum = 0;
            /** 每个时间分桶最多保留两个均值极值及两端点。 */
            int bins = (budget - 2) / 2;
            /** 将可见时间换算为分桶宽度。 */
            double ticksPerBin = Math.Max(1, (endUtc - startUtc).Ticks) / (double)bins;
            /** 限制均值曲线占用的绘图点数。 */
            List<AveragePoint> points = new List<AveragePoint>(Math.Min(budget, end - first));
            /** 尚未处理任何可见分桶。 */
            int currentBin = -1;
            /** 保存当前分桶内的最小均值。 */
            AveragePoint minimum = new AveragePoint();
            /** 保存当前分桶内的最大均值。 */
            AveragePoint maximum = new AveragePoint();
            /** 保存最后一个可见均值以保证曲线到达最新数据。 */
            AveragePoint last = new AveragePoint();
            /** 每个原始样本最多进入和离开窗口各一次。 */
            while (index < end)
            {
                /** 同一批设备数据共享电脑接收时间。 */
                DateTime time = At(index).TimeUtc;
                /** 窗口左边界不包含恰好一秒以前的样本。 */
                long cutoff = time.Ticks - TimeSpan.TicksPerSecond;
                /** 从移动和中移除已经过期的原始样本。 */
                while (oldest < index && At(oldest).TimeUtc.Ticks <= cutoff)
                {
                    /** 同步移除过期样本的数值。 */
                    sum -= At(oldest).Value(metric);
                    /** 推进有效窗口起点。 */
                    oldest++;
                }
                /** 先完整纳入同一接收批次，再生成一个平均点。 */
                do
                {
                    /** 保留每个有效原始样本的相同权重。 */
                    sum += At(index).Value(metric);
                    /** 前进到下一条样本。 */
                    index++;
                }
                while (index < end && At(index).TimeUtc == time);
                /** 可见区之前的数据只用于计算，不绘制曲线点。 */
                if (time < startUtc) continue;
                /** 基于完整移动窗口计算该批样本的均值。 */
                AveragePoint point = new AveragePoint(time, sum / (index - oldest));
                /** 计算当前均值对应的绘图分桶。 */
                double position = (time - startUtc).Ticks / ticksPerBin;
                /** 限制分桶索引以容纳窗口边界附近的新数据。 */
                int bin = position >= bins ? bins - 1 : position <= 0 ? 0 : (int)position;
                /** 开始新分桶时先输出上个分桶的极值。 */
                if (bin != currentBin)
                {
                    /** 首个可见点始终保留。 */
                    if (currentBin < 0) AddAverageUnique(points, point);
                    /** 后续分桶先按时间顺序输出之前的极值。 */
                    else FlushAverageExtrema(points, minimum, maximum);
                    /** 开始收集新分桶。 */
                    currentBin = bin;
                    /** 初始最小值和最大值都等于当前均值。 */
                    minimum = maximum = point;
                }
                else
                {
                    /** 保留分桶中的最低均值。 */
                    if (point.Value < minimum.Value) minimum = point;
                    /** 保留分桶中的最高均值。 */
                    if (point.Value > maximum.Value) maximum = point;
                }
                /** 记住最后一个接收时刻。 */
                last = point;
            }
            /** 输出最后一个分桶及曲线终点。 */
            if (currentBin >= 0)
            {
                /** 按时间顺序输出最后一组极值。 */
                FlushAverageExtrema(points, minimum, maximum);
                /** 即使不是极值也保留最新均值。 */
                AddAverageUnique(points, last);
            }
            /** 转换为只供界面读取的快照数组。 */
            return points.ToArray();
        }

        /// <summary>按时间顺序向结果追加分桶内的均值极值。</summary>
        /// <param name="points">待绘制的均值曲线。</param>
        /// <param name="minimum">分桶中的最小均值。</param>
        /// <param name="maximum">分桶中的最大均值。</param>
        private static void FlushAverageExtrema(List<AveragePoint> points, AveragePoint minimum, AveragePoint maximum)
        {
            /** 先写入较早出现的极值。 */
            AddAverageUnique(points, minimum.TimeUtc <= maximum.TimeUtc ? minimum : maximum);
            /** 再写入较晚出现的极值。 */
            AddAverageUnique(points, minimum.TimeUtc <= maximum.TimeUtc ? maximum : minimum);
        }

        /// <summary>追加均值曲线点并去除相邻的重复时间。</summary>
        /// <param name="points">待绘制的均值曲线。</param>
        /// <param name="point">需要追加的平均点。</param>
        private static void AddAverageUnique(List<AveragePoint> points, AveragePoint point)
        {
            /** 同一接收时刻只保留一个平均点。 */
            if (points.Count == 0 || points[points.Count - 1].TimeUtc != point.TimeUtc) points.Add(point);
        }

        private ChartSample At(int index) { return _ring[(_start + index) % Capacity]; }

        private void FlushExtrema(List<ChartSample> points, int minIndex, int maxIndex)
        {
            if (minIndex < 0) return;
            AddUnique(points, At(Math.Min(minIndex, maxIndex)));
            AddUnique(points, At(Math.Max(minIndex, maxIndex)));
        }

        private static void AddUnique(List<ChartSample> points, ChartSample sample)
        {
            if (points.Count == 0 || !Object.ReferenceEquals(points[points.Count - 1], sample)) points.Add(sample);
        }

        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }
    }
}
