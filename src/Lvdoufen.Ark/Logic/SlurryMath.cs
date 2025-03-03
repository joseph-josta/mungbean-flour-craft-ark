using System;
using Lvdoufen.Ark.Contracts;

namespace Lvdoufen.Ark.Logic
{
    // 浆液换算。波美度读数是车间最常用的口径，干物率靠烘干法标定过的两条系数推
    public static class SlurryMath
    {
        public const double BaumeScale = 145.0;
        private const double K1 = 0.982;
        private const double K2 = 0.0215;      // 过 14°Bé 之后一次项偏小，靠二次项补
        public const double StarchDensity = 1.512;
        public static double GravityFromBaume(double baume)
        {
            if (baume <= -3.0 || baume >= 96.0)
            {
                // 超出常规读数范围，多半是比重计没洗净或浆面有泡沫
                throw new ArgumentOutOfRangeException("baume", "波美度读数异常：" + baume);
            }
            return BaumeScale / (BaumeScale - baume);
        }
        public static double BaumeFromGravity(double sg)
        {
            if (sg <= 0.2)
            {
                return 0;
            }
            return BaumeScale - BaumeScale / sg;
        }
        public static double DrySolidPct(double baume)
        {
            double b = baume < 0 ? 0 : baume;
            double w = K1 * b + K2 * b * b;
            return w > 55.0 ? 55.0 : w;      // 一段磨浆不可能比这更稠
        }

        // 温度每升 1 ℃，同浓度浆液比重掉约 0.00021，读数统一折到 20 ℃ 再进库
        public static double BaumeCorrected(double read, double tempC)
        {
            double sgRead = BaumeScale / (BaumeScale - read);
            double sg20 = sgRead * (1.0 + 0.00021 * (tempC - 20.0));
            return BaumeFromGravity(sg20);
        }

        // 干物守恒：把 b0 的浆液兑到 b1，需要补的清水量
        public static double WaterToDilute(double massKg, double b0, double b1)
        {
            if (b1 >= b0 || massKg <= 0)
            {
                return 0;
            }
            double w0 = DrySolidPct(b0) / 100.0;
            double w1 = DrySolidPct(b1) / 100.0;
            if (w1 <= 0)
            {
                return 0;
            }
            return Math.Round(massKg * (w0 / w1 - 1.0), 2);
        }

        // 反过来要提浓，只能掺干淀粉，掺量按干物差补
        public static double StarchToThicken(double massKg, double b0, double b1, double starchMoisturePct)
        {
            if (b1 <= b0 || massKg <= 0)
            {
                return 0;
            }
            double w1 = DrySolidPct(b1) / 100.0;
            double solidNow = massKg * DrySolidPct(b0) / 100.0;
            double target = (massKg + 0.0) * w1;
            double need = (target - solidNow) / (1.0 - w1);
            double dryFactor = 1.0 - starchMoisturePct / 100.0;
            return dryFactor <= 0 ? 0 : Math.Round(need / dryFactor, 2);
        }
        public static double SlurryMassFromVolume(double liters, double baume)
        {
            return liters * GravityFromBaume(baume);
        }

        // 斯托克斯沉速，单位 m/s；粒径按微米给，黏度按 mPa·s 给
        public static double SettlingVelocity(double particleUm, double rhoSolid,
            double rhoLiquid, double viscMpaS)
        {
            double d = particleUm * 1e-6;
            double mu = viscMpaS * 1e-3;
            if (mu <= 0)
            {
                return 0;
            }
            double v = d * d * (rhoSolid - rhoLiquid) * 9.80665 / (18.0 * mu);
            return v < 0 ? 0 : v;
        }

        // 沉淀池静置时长下限：池深除以沉速，加一成保险
        public static double RestHoursFor(double fillCm, double velocityMms)
        {
            double mm = fillCm * 10.0;
            double perHour = velocityMms * 3600.0;
            if (perHour <= 0.001)
            {
                return 24.0;
            }
            return Math.Round(mm / perHour * 1.1, 1);
        }
        public static SlurryResult ComposeSheet(double slurryKg, double baume, double tempC,
            double starchKg, double targetBaume)
        {
            double sg = GravityFromBaume(baume);
            double corr = BaumeCorrected(baume, tempC);
            double dry = DrySolidPct(corr);
            var res = new SlurryResult
            {
                SpecificGravity = Math.Round(sg, 4),
                DrySolidPct = Math.Round(dry, 2),
                SlurryMassKg = Math.Round(slurryKg, 2),
                StarchInSlurryKg = Math.Round(starchKg, 3),
                WaterToAddKg = WaterToDilute(slurryKg, corr, targetBaume)
            };
            res.Blocks.Add(new CalcBlock
            {
                Label = "比重（20℃折算）", Value = Math.Round(1.0 / (BaumeScale - corr) * BaumeScale, 4),
                UnitText = "—", Formula = "ρ = 145 / (145 − °Bé)"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "干物率", Value = Math.Round(dry, 2), UnitText = "%",
                Formula = "w = 0.982·B + 0.0215·B²", Caveat = "B 为 20 ℃ 折算波美度"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "浆中淀粉量", Value = Math.Round(starchKg, 2), UnitText = "kg",
                Formula = "m_st = m_浆 · w · k_纯"
            });
            if (res.WaterToAddKg > 0)
            {
                res.Blocks.Add(new CalcBlock
                {
                    Label = "兑水至 " + targetBaume.ToString("0.0") + "°Bé 需加水",
                    Value = res.WaterToAddKg, UnitText = "kg",
                    Formula = "Δm_w = m·(w₀/w₁ − 1)"
                });
            }
            return res;
        }
    }
}
