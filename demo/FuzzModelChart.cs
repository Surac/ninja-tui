// tui-demo --fuzz-model, a chart of wild numbers (huge, tiny, negative, not finite) in every kind: it has to come back
// from drawing and keep its marker on a category.
using System;
using NjTui;

namespace TuiDemo {

    /// <summary>Draws charts of random extreme values.</summary>
    sealed class ChartSubject : Subject {
        readonly Random _make;
        ChartView _chart;
        int _marker;

        /// <summary>Sizes and values come from the random source.</summary>
        public ChartSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "chart"; } }

        /// <summary>A number of any size.</summary>
        static double Value(Random r) {
            double[] odd = { 0, -0.0, 1, -1, 1e-7, 5e-324, 1e308, -1e308, 1.0000001e308, double.MaxValue, -double.MaxValue, 999999999999999, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e17, 1e17 + 16, -1e-9 };
            return r.Next(2) == 0 ? odd[r.Next(odd.Length)] : (r.NextDouble() - 0.3) * Math.Pow(10, r.Next(-8, 9));
        }

        /// <summary>New data for the chart.</summary>
        ChartData Data(Random r) {
            ChartData data = new ChartData();
            int cats = r.Next(8), series = 1 + r.Next(4);
            double same = Value(r);
            bool flat = r.Next(8) == 0;
            for (int k = 0; k < cats; k++) {
                data.Categories.Add("c" + k);
            }
            for (int s = 0; s < series; s++) {
                ChartSeries se = new ChartSeries("s" + s);
                for (int k = 0; k < cats; k++) {
                    se.Values.Add(flat ? same : Value(r));
                }
                data.Series.Add(se);
            }
            return data;
        }

        public override void Build(UiApp app, Dialog d) {
            _chart = new ChartView(1, 1, 3 + _make.Next(75), 1 + _make.Next(17), Data(_make));
            _chart.Kind = (ChartKind)_make.Next(5);
            d.Add(_chart);
            d.FocusOn(_chart);
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(6);
            int n = _chart.Data.Categories.Count;
            if (pick == 0) {
                what = "new data";
                _chart.Data = Data(r);
                _chart.Marker = _marker = 0;
                return "l";                              // the legend goes or comes: the screen is drawn
            }
            if (pick == 1) {
                what = "kind";
                return "k";
            }
            if (pick == 2) {
                what = "legend";
                return "l";
            }
            bool left = pick == 3;
            what = left ? "Left" : "Right";
            if (n > 0) {
                _marker = (_marker + (left ? n - 1 : 1)) % n;
            }
            return left ? "\x1b[D" : "\x1b[C";
        }

        public override string Check() {
            return _chart.Marker != _marker ? "marker: expected " + _marker + ", is " + _chart.Marker : null;
        }
    }
}
