using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

using ShapeGrammar3D.Classes.Elements;

namespace ShapeGrammar3D.Classes.Rules
{
    [Serializable]
    public class SG_AutoRule041_3D : SG_Rule
    {

        // --- properties ---
        public string ElemName { get; set; }
        // public int Option { get; set; }
        public int[] Domain { get; set; }
        public double MinRatio { get; set; }

        // --- constructors ---
        public SG_AutoRule041_3D()
        {
        }

        public SG_AutoRule041_3D(string _eName, int[] _domain, double minRatio = 0.0)
        {
            RuleState = State.alpha;
            Name = "SG_AutoRule041-3D";
            ElemName = _eName;
            //Option = _opt;
            Domain = _domain;
            MinRatio = Math.Clamp(minRatio, 0.0, 1.0);

            RuleMarker = UT.RULE041_MARKER;

        }

        // --- methods ---
        public override RuleIterationTarget IterationTarget => RuleIterationTarget.Studs;

        public override string RuleOperation(ref SG_Shape ss_ref, ref SG_Genotype gt)
        {
            // inherit cross-section from existing elements; fall back to 10×10 rect
            SH_CrossSection_Beam def_crosec = ss_ref.Elems?
                .OfType<SG_Elem1D>()
                .FirstOrDefault()?.CrossSection;
            if (def_crosec == null)
            {
                var fallback = new SH_CrossSection_Rectangle(10, 10);
                fallback.Material = (SH_Material)SH_Material_Isotrop.Default_Material();
                def_crosec = fallback;
            }
            // find relevant range in genotype
            int sid = -999;
            int eid = -999;
            List<int> selectedIntGenes;
            List<double> selectedDGenes;

            gt.FindRange(ref sid, ref eid, UT.RULE041_MARKER);

            if (sid == -999 || eid == -999)
            {
                return "Autorule041-3D - wrong marker";
            }

            // extract relevant genes
            selectedIntGenes = gt.IntGenes.GetRange(sid, eid - sid);
            selectedDGenes = gt.DGenes.GetRange(sid, eid - sid);

            double range = Domain[1] - Domain[0];

            var relevantElems = ss_ref.Elems.Where(e => e.Name == "3DAR2").ToList();
            var initialElems = ss_ref.Elems.Where(e => e.Autorule == UT.RULE010_MARKER).ToList();
            int geneCount = selectedIntGenes.Count;
            int addedCount = 0;
            var activated = new bool[relevantElems.Count];
            var eligible = new List<int>();

            for (int i = 0; i < relevantElems.Count; i++)
            {
                int geneIdx = i % geneCount;
                double optionDbl = selectedDGenes[geneIdx] * range + Domain[0];
                double roundedOptDbl = Math.Round(optionDbl, 0);
                int optionNumber = (int)roundedOptDbl;

                // 0 = no diagonals for this stud (domain must include 0, e.g. [0,3])
                if (optionNumber == 0)
                    continue;

                var re = (SG_Elem1D)relevantElems[i];
                var rightElems = initialElems.
                    Where(e => e.Nodes[0].Pt.DistanceTo(re.Nodes[0].Pt) < UT.PRES).ToList();
                var leftElems = initialElems.
                    Where(e => e.Nodes[1].Pt.DistanceTo(re.Nodes[0].Pt) < UT.PRES).ToList();

                Point3d tip = re.Nodes[1].Pt;
                Point3d rightElemPt, leftElemPt = new Point3d();
                Line line = new Line();
                bool hasCandidate = false;
                bool shouldActivate = selectedIntGenes[geneIdx] != 0;
                bool activatedNow = false;

                if (rightElems.Count != 0)
                {
                    rightElemPt = rightElems[0].Nodes[1].Pt;
                    if (optionNumber == 2 || optionNumber == 3)
                    {
                        hasCandidate = true;
                        if (!shouldActivate) goto LEFT_SIDE;
                        line = new Line(tip, rightElemPt);
                        SG_Elem1D newElem = new SG_Elem1D(line, -999, "3DAR4", def_crosec) { Autorule = UT.RULE041_MARKER };
                        ss_ref.AddNewElement(newElem);
                        addedCount++;
                        activatedNow = true;
                    }
                }
            LEFT_SIDE:
                if (leftElems.Count != 0)
                {
                    leftElemPt = leftElems[0].Nodes[0].Pt;
                    if (optionNumber == 1 || optionNumber == 3)
                    {
                        hasCandidate = true;
                        if (!shouldActivate) goto FINISH_STUD;
                        line = new Line(tip, leftElemPt);
                        SG_Elem1D newElem = new SG_Elem1D(line, -999, "3DAR4", def_crosec) { Autorule = UT.RULE041_MARKER };
                        ss_ref.AddNewElement(newElem);
                        addedCount++;
                        activatedNow = true;
                    }
                }
            FINISH_STUD:
                if (hasCandidate) eligible.Add(i);
                activated[i] = activatedNow;
            }

            if (MinRatio > 0.0 && eligible.Count > 0)
            {
                int activeCount = eligible.Count(idx => activated[idx]);
                int target = (int)Math.Ceiling(MinRatio * eligible.Count);

                foreach (int idx in eligible)
                {
                    if (activeCount >= target) break;
                    if (activated[idx]) continue;

                    var re = (SG_Elem1D)relevantElems[idx];
                    var rightElems = initialElems.Where(e => e.Nodes[0].Pt.DistanceTo(re.Nodes[0].Pt) < UT.PRES).ToList();
                    var leftElems = initialElems.Where(e => e.Nodes[1].Pt.DistanceTo(re.Nodes[0].Pt) < UT.PRES).ToList();
                    if (rightElems.Count == 0 && leftElems.Count == 0) continue;

                    var tip = re.Nodes[1].Pt;
                    if (rightElems.Count != 0)
                    {
                        var ln = new Line(tip, rightElems[0].Nodes[1].Pt);
                        if (ln.IsValid && ln.Length > UT.PRES)
                        {
                            ss_ref.AddNewElement(new SG_Elem1D(ln, -999, "3DAR4", def_crosec) { Autorule = UT.RULE041_MARKER });
                            addedCount++;
                            activated[idx] = true;
                            activeCount++;
                            continue;
                        }
                    }
                    if (leftElems.Count != 0)
                    {
                        var ln = new Line(tip, leftElems[0].Nodes[0].Pt);
                        if (ln.IsValid && ln.Length > UT.PRES)
                        {
                            ss_ref.AddNewElement(new SG_Elem1D(ln, -999, "3DAR4", def_crosec) { Autorule = UT.RULE041_MARKER });
                            addedCount++;
                            activated[idx] = true;
                            activeCount++;
                        }
                    }
                }
            }

            return $"Auto-rule 041-3D: {addedCount} diagonals added from {relevantElems.Count} studs";
        }

    }
}
