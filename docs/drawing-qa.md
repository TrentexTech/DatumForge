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
| 23–27 | The same dimension, leader, radius and ordinary text at 10, 2, 6 and 10 pixels per millimetre in millimetres, centimetres, metres, inches and feet |
| 28 | Oblique wide and narrow text, including blank space outside each rotated box and a crossing window entirely inside it |
| 29 | Outward-facing elbows, two lines of dimension text, label padding and placement before and after SVG export and reimport |
| 30 | A line over a label over a second line, including changes to visibility, opacity and locking under a stationary pointer |
| 31 | Crossing the spatial index threshold from 127 to 129 objects, then undoing and redoing both additions |
| 32 | Selection inside and beyond both flat ends of a diagonal stroke over a thinner line |

Use the reference zoom for each drawing when checking it by hand. The automated cases set the view explicitly. SVG checks use DatumForge’s own importer. They do not predict font substitution in other applications.
