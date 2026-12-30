# Drawing QA

Run the viewport regression cases in a fresh test host from the repository root.

```powershell
dotnet test DatumForge.slnx -c Release --filter "FullyQualifiedName~DrawingQa"
```

By default the tests build independent scenes in memory. To replay the same checks against a numbered QA project, set `DATUMFORGE_QA_PROJECT` to its absolute .dfproj path in the test process. For example, run this from the repository root in a fresh PowerShell session.

```powershell
$env:DATUMFORGE_QA_PROJECT = (Resolve-Path "$HOME\Documents\DF\QA\QA.dfproj").Path
try {
    dotnet test DatumForge.slnx -c Release --filter "FullyQualifiedName~DrawingQa"
} finally {
    Remove-Item Env:DATUMFORGE_QA_PROJECT
}
```

The runner reads a fresh copy for each case. It matches the two-digit prefix followed by a space. A missing or ambiguous drawing fails the case. Changes to visibility, zoom, geometry and selection stay in memory. The viewport uses a 600 × 400 headless window, Select for picks and Circle for testing committed snap points.

| Drawing | What the test checks |
| --- | --- |
| 16–17 | Open and filled arrows, a short span, inline and offset labels, angular extensions, a reflex arc and both radial elbows |
| 19 | 144 distinct holes, rendered and selectable rims at opposite corners, empty centers, both leader elbows and the top dimension after returning |
| 20 | Conics and empty chords, Bézier and spline picks, and agreement between snap preview and committed center, quadrant, endpoint and intersection coordinates |
| 21 | A closed 120 × 70 mm plate, two slots with semicircular caps, four 9 mm holes, SVG labels and visible text after reimport |
| 22 | Locked-axis inspection and move rejection, hidden-line visibility toggles and printable SVG content |
