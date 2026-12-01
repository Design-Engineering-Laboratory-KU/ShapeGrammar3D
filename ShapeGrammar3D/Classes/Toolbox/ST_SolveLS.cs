using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using CSparse;
using CSparse.Storage;
using CSparse.Double;
using CSparse.Double.Factorization;


namespace ShapeGrammar3D.Classes.Toolbox
{
    public class SolveLS
    {
        // --- field ---
        public TB_Model Mdl { get; private set; }
        public int N_DOF { get; private set; }

        // --- profiling hook ---
        // When this dictionary is non-null, every sub-stage of Solve() adds its elapsed
        // wall-clock time (in ms) under a key prefixed with "FEM[". Set it in the caller
        // to record cumulative timings across many evaluations, leave null for production
        // use to keep overhead at zero.  Stopwatch overhead is ~100 ns per Start/Stop pair.
        public static Dictionary<string, double> ProfileMsAccumulator;

        // --- constructors --- 
        public SolveLS() { }
        public SolveLS(ref TB_Model _mdl)
        {
            // Use the supplied, fully initialized model instead of JSON deep copy
            Mdl = _mdl;
            N_DOF = 6;

            Solve();
        }


        // --- methods ---

        private void Solve()
        {
            bool profile = ProfileMsAccumulator != null;
            var sw = profile ? new Stopwatch() : null;
            int dispLen = N_DOF * Mdl.Nodes.Count;

            // global stiffness matrix (sparse: a frame has ~12 non-zeros per row, so a
            // dense N×N matrix wasted O(N²) memory and time in assembly and BC handling)
            if (profile) sw.Restart();
            CompressedColumnStorage<double> kG = CreateGlobalStiffMX();
            Mdl.KG = kG;
            if (profile) Accum(sw, "FEM[AssembleK]");

            // load vector
            if (profile) sw.Restart();
            DenseMatrix lV = CreateLoadMX();
            Mdl.LM = lV.Clone();
            if (profile) Accum(sw, "FEM[AssembleLoad]");

            // Reaction initialization
            foreach (TB_Support s in Mdl.Sups)
            {
                s.InitializeReact(lV.ColumnCount);
            }

            // boundary conditions: a constrained DOF gets a unit row/column in K and a
            // zero load; the load that sat on it is kept as part of the reaction
            if (profile) sw.Restart();
            var constrained = new bool[dispLen];
            foreach (Node n in Mdl.Nodes.Where(n => n.Sup != null))
            {
                for (int i = 0; i < N_DOF; i++)
                {
                    if (n.Sup.Conditions[i] == false)
                        continue;

                    int ind = N_DOF * n.Id.Value + i;
                    constrained[ind] = true;

                    for (int j = 0; j < lV.ColumnCount; j++)
                    {
                        n.Sup.React[j][i] = -1 * lV[ind, j];
                        lV[ind, j] = 0;
                    }
                }
            }
            CompressedColumnStorage<double> kGs = ApplyBoundaryConditions(kG, constrained);
            if (profile) Accum(sw, "FEM[ApplyBC]");

            var order = ColumnOrdering.MinimumDegreeAtPlusA;

            // Factor once, solve for every load case.
            if (profile) sw.Restart();
            SparseLU lu = SparseLU.Create(kGs, order, Common.PRES);
            if (profile) Accum(sw, "FEM[LuFactor]");

            if (profile) sw.Restart();
            for (int i = 0; i < lV.ColumnCount; i++)
            {
                double[] b = lV.Column(i);
                double[] disp = Vector.Create(dispLen, 0.0);

                lu.Solve(b, disp);

                Mdl.Disps.Add(disp);

                for (int j = 0; j < Mdl.Nodes.Count; j++)
                {
                    double[] vals = new double[6];
                    Array.Copy(disp, N_DOF * j, vals, 0, 6);
                    Mdl.Nodes[j].Disps.Add(vals);
                }
            }
            if (profile) Accum(sw, "FEM[LuSolve]");

            // reaction forces: K (without BC) · d at the support DOFs
            if (profile) sw.Restart();
            var fm = new double[dispLen];
            for (int i = 0; i < lV.ColumnCount; i++)
            {
                kG.Multiply(Mdl.Disps[i], fm);
                foreach (TB_Support s in Mdl.Sups)
                {
                    int sid = s.Node.Id.Value * N_DOF;
                    for (int j = 0; j < N_DOF; j++)
                    {
                        s.React[i][j] += fm[sid + j];
                    }
                }
            }
            if (profile) Accum(sw, "FEM[Reactions]");
        }

        private static void Accum(Stopwatch sw, string key)
        {
            sw.Stop();
            var dict = ProfileMsAccumulator;
            if (dict == null) return;
            double ms = sw.Elapsed.TotalMilliseconds;
            lock (dict)
            {
                if (dict.TryGetValue(key, out double existing))
                    dict[key] = existing + ms;
                else
                    dict[key] = ms;
            }
        }

        /// <summary>Assembles the global stiffness matrix (no boundary conditions) in sparse form.</summary>
        public CompressedColumnStorage<double> CreateGlobalStiffMX()
        {
            int lenMX = Mdl.Nodes.Count * N_DOF;
            int blk = 2 * N_DOF;
            var coo = new CoordinateStorage<double>(lenMX, lenMX, Math.Max(1, Mdl.Elem1Ds.Count * blk * blk));
            var dof = new int[blk];

            foreach (TB_Element_1D e in Mdl.Elem1Ds)
            {
                int snid = N_DOF * e.Nodes[0].Id.Value;
                int enid = N_DOF * e.Nodes[1].Id.Value;
                for (int i = 0; i < N_DOF; i++)
                {
                    dof[i] = snid + i;
                    dof[N_DOF + i] = enid + i;
                }

                for (int i = 0; i < blk; i++)
                    for (int j = 0; j < blk; j++)
                    {
                        double v = e.EKG[i, j];
                        if (v != 0.0) coo.At(dof[i], dof[j], v);
                    }
            }

            return SparseMatrix.OfIndexed(coo);
        }

        /// <summary>
        /// Copy of <paramref name="k"/> with every constrained row and column zeroed and a
        /// unit diagonal on the constrained DOFs.
        /// </summary>
        private static CompressedColumnStorage<double> ApplyBoundaryConditions(
            CompressedColumnStorage<double> k, bool[] constrained)
        {
            int n = k.RowCount;
            var coo = new CoordinateStorage<double>(n, n, k.NonZerosCount + n);
            int[] colPtr = k.ColumnPointers;
            int[] rowIdx = k.RowIndices;
            double[] vals = k.Values;

            for (int col = 0; col < n; col++)
            {
                if (constrained[col])
                {
                    coo.At(col, col, 1.0);
                    continue;
                }
                for (int p = colPtr[col]; p < colPtr[col + 1]; p++)
                {
                    int row = rowIdx[p];
                    if (!constrained[row]) coo.At(row, col, vals[p]);
                }
            }

            return SparseMatrix.OfIndexed(coo);
        }

        private DenseMatrix CreateLoadMX()
        {
            int[] LCs = Mdl.LCs;
            DenseMatrix loadMX = new DenseMatrix(N_DOF * Mdl.Nodes.Count, LCs.Length);

            foreach (TB_Load l in Mdl.Loads)
            {
                int lc = Array.IndexOf(LCs, l.Lc);
                if (!(l is TB_Load_Point pl)) continue;

                // int nid = pl.Node.Id.Value;
                List<double> lds = pl.Loads;

                for (int i = 0; i < N_DOF; i++)
                {
                    double val = lds[i] * Math.Pow(10, 3);
                    // [kN]-->[N], [kNm]-->[Nm]

                    if (pl.Node?.Id == null) continue;
                    loadMX[N_DOF * pl.Node.Id.Value + i, lc] += val;
                }
            }

            return loadMX;
        }


    }
}
