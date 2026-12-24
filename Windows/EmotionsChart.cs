using System.Windows;
using System.Windows.Media;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;

namespace AudioRecorderTrayApp
{
    internal static class EmotionsChart
    {
        public static PlotModel Build(ChartData data)
        {
            var model = new PlotModel { PlotMargins = new OxyThickness(56, 16, 24, double.NaN), Background = OxyColors.Transparent };
            var segments = new CategoryAxis
            {
                Position = AxisPosition.Bottom,
                Angle = -35,
                IsZoomEnabled = false,
                IsPanEnabled = false,
                AxisTickToLabelDistance = 12,
                FontSize = 12
            };
            segments.Labels.AddRange(data.Segments);
            model.Axes.Add(segments);
            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Left,
                Minimum = 0,
                Maximum = 10,
                Title = "Интенсивность",
                IsZoomEnabled = false,
                IsPanEnabled = false
            });

            // The legend in SessionReportView.xaml uses the same colors.
            AddSeries("Страх/Тревога", data.FearAnxiety, OxyColor.FromRgb(255, 183, 77));
            AddSeries("Стыд", data.Shame, OxyColor.FromRgb(229, 115, 115));
            AddSeries("Злость", data.Anger, OxyColor.FromRgb(220, 53, 69));
            AddSeries("Радость/Интерес", data.JoyInterest, OxyColor.FromRgb(66, 165, 245));
            return model;

            void AddSeries(string title, List<double>? values, OxyColor color)
            {
                if (values is not { Count: > 0 })
                    return;
                var series = new LineSeries
                {
                    Title = title,
                    Color = color,
                    StrokeThickness = 2.5,
                    MarkerType = MarkerType.Circle,
                    MarkerSize = 4,
                    MarkerFill = color,
                    MarkerStroke = OxyColors.White,
                    MarkerStrokeThickness = 1,
                    TrackerFormatString = "{0}\n{2}: {4:0.0}"
                };
                // The model may return more values than segments, or fewer.
                series.Points.AddRange(values.Take(data.Segments.Count).Select((value, i) => new DataPoint(i, value)));
                model.Series.Add(series);
            }
        }

        /// <summary>OxyPlot does not see WPF resources, so the colors are copied on every theme change.</summary>
        public static void ApplyTheme(PlotModel model, FrameworkElement resources)
        {
            var text = Resource("TextPrimary");
            var border = Resource("BorderColor");
            model.TextColor = text;
            model.PlotAreaBorderColor = border;
            foreach (var axis in model.Axes)
            {
                axis.TextColor = axis.TitleColor = text;
                axis.AxislineColor = axis.TicklineColor = border;
                axis.MajorGridlineColor = OxyColor.FromAColor(64, border);
                axis.MinorGridlineColor = OxyColor.FromAColor(32, border);
            }

            OxyColor Resource(string key)
            {
                var color = ((SolidColorBrush)resources.FindResource(key)).Color;
                return OxyColor.FromArgb(color.A, color.R, color.G, color.B);
            }
        }
    }
}
