// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC.Search
{
    public static class PeriapsisSafety
    {
        public const double LunarBuffer=10000;
        public const double Reserve=25;
        public static double ComputeSafePeriapsisRadius(double radius,double atmosphere,double terrain=0,
            bool lunar=false,double requested=0)
        {
            if (!(radius>0 && atmosphere>=0 && requested>=0 && MathCompat.IsFinite(radius+atmosphere+terrain+requested)))
                throw new ArgumentException("Dados de superfície inválidos.");
            double clearance=lunar ? Max(LunarBuffer,Max(.01*radius,.05*atmosphere)) : Max(5000,.001*radius);
            return Max(radius+atmosphere+Max(clearance,requested),terrain+clearance);
        }
        public static double ComputeSafePeriapsisRadius(BodySnapshot b,bool lunar=false,double requested=0) =>
            ComputeSafePeriapsisRadius(b.Radius,b.Atmosphere,b.TerrainRadius,lunar,requested);
        public static double PlannedAltitude(BodySnapshot b,double margin)
        {
            if (!(margin>=0 && MathCompat.IsFinite(margin))) throw new ArgumentException("Margem inválida.");
            double altitude=Max(b.Atmosphere+margin,ComputeSafePeriapsisRadius(b)-b.Radius+Reserve);
            if (!(altitude<b.Soi-b.Radius)) throw new ArgumentException("Sem corredor seguro dentro da SOI de "+b.Name);
            return altitude;
        }
        public static string Issue(BodySnapshot b,double pe,double ut,bool lunar=false)
        {
            double floor=ComputeSafePeriapsisRadius(b,lunar);
            if(pe>=floor && pe<b.Soi) return null;
            return FormattableString.Invariant($"[COLISÃO / ABAIXO DO MÍNIMO] {b.Name} Pe alt.={pe-b.Radius:F3} m mínimo seguro={floor-b.Radius:F3} m SOI={b.Soi:R} m UT={ut:R}");
        }
        public static double CircularRadius(BodySnapshot b,double margin,double km,bool high,out bool clamped)
        {
            if (!(km>=0 && MathCompat.IsFinite(km))) throw new ArgumentException("Altitude inválida em km.");
            double low=PlannedAltitude(b,margin);
            double highAlt=.85*(b.Soi-b.Radius);
            if (!(low<highAlt)) throw new ArgumentException("Sem faixa de estacionamento segura em "+b.Name);
            double alt=km==0 ? (high ? Sqrt((b.Radius+low)*b.Soi)-b.Radius : low) : 1000*km;
            double value=Max(low,Min(highAlt,alt));
            clamped=value!=alt;
            return b.Radius+value;
        }
    }
}
