#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

' ============================================================================
'  Ensemble learning tutorial (standard library edition)
'
'  bezdekIris.csv -> NumericTable -> train / test split
'   -> ensemble.voting / bagging / stacking (classification)
'   -> ensemble.boruta feature selection
'   -> model bundle (manifest + csv) -> md report
'
'  Run:
'      vbs.exe ensemble.vb
'
'  The demo keeps two of the three iris species (versicolor vs virginica — the
'  pair that actually overlaps), because that is the task the binary base
'  learners of the framework are designed for:
'
'      logistic : binary classification (continuous features)
'      xgboost  : binary classification (boosted trees)
'      svm      : binary and multi-class
'      bayes    : discrete features only, so it is not used on the continuous
'                 iris measurements
'
'  The three integrators answer the same question in different ways:
'
'      voting   : several different algorithms vote (soft voting = mean posterior)
'      bagging  : one algorithm, trained on bootstrap resamples of the samples
'      stacking : base models feed out-of-fold predictions to a meta learner
' ============================================================================

dim file = here("../../data/bezdekIris.csv")

' ---------------------------------------------------------------------------
' 1. Load the iris table
'
'    The csv file stores the species name as the row name, so the class is read
'    from the row names and written back as the label column species.
' ---------------------------------------------------------------------------
dim dataset = read.csv(file, columns:={"D1", "D2", "D3", "D4"})
dim species_names = table.rowNames(dataset)
dim species As New List(Of String)
dim labels(dataset.nsamples - 1) as double
dim binary As New List(Of Integer)

for i = 0 to species_names.length - 1
    if not species.Contains(species_names(i)) then call species.Add(species_names(i))

    labels(i) = species.IndexOf(species_names(i)) + 1

    ' keep versicolor + virginica, drop the trivially separable setosa
    if species.IndexOf(species_names(i)) >= 1 then call binary.Add(i)
next

call table.setLabel(dataset, "species", labels)

dim subset = table.rows(dataset, binary.ToArray)

call console.WriteLine($"dataset: {subset.nsamples} samples x {subset.nfeatures} features, classes: {species(1)} vs {species(2)}")

' ---------------------------------------------------------------------------
' 2. Train / test split
'
'    Every 5th sample is held out, so both classes appear in both sets.
' ---------------------------------------------------------------------------
dim test_index As New List(Of Integer)
dim train_index As New List(Of Integer)

for i = 0 to subset.nsamples - 1
    if i mod 5 = 0 then
        call test_index.Add(i)
    else
        call train_index.Add(i)
    end if
next

dim train = table.rows(subset, train_index.ToArray)
dim test = table.rows(subset, test_index.ToArray)

call console.WriteLine($"split  : train = {train.nsamples}, test = {test.nsamples}")
call console.WriteLine($"classifiers: {String.Join(", ", ensemble.classifiers())}")

' ---------------------------------------------------------------------------
' 3. Train the three integrators
'
'    The base learners are picked by name (see ensemble.classifiers()), so no
'    CLR type shows up in the script.
' ---------------------------------------------------------------------------
' xgboost is also available, but it echoes its boosting trace to the console and
' would bury the tutorial output; enable it with {"logistic", "svm", "xgboost"}
dim learners = New String() {"logistic", "svm"}

dim vote = ensemble.voting(train, "species", learners)
dim bag = ensemble.bagging(train, "species", "svm", 10)
dim stack = ensemble.stacking(train, "species", learners, "logistic", 5)

call console.WriteLine()
call console.WriteLine($"{"integrator",-12}{"train",-10}{"test",-10}{"base models"}")

call console.WriteLine($"{"voting",-12}{ensemble.accuracy(vote, train, "species"),-10:F4}{ensemble.accuracy(vote, test, "species"),-10:F4}{vote.baseModels}")
call console.WriteLine($"{"bagging",-12}{ensemble.accuracy(bag, train, "species"),-10:F4}{ensemble.accuracy(bag, test, "species"),-10:F4}{bag.baseModels}")
call console.WriteLine($"{"stacking",-12}{ensemble.accuracy(stack, train, "species"),-10:F4}{ensemble.accuracy(stack, test, "species"),-10:F4}{stack.baseModels}")

' ---------------------------------------------------------------------------
' 4. Per sample prediction and the posterior probability of the voting model
' ---------------------------------------------------------------------------
dim truth = table.label(test, "species")
dim predicted = vote.predictTable(test)
dim posterior = vote.probability(test.features(0))
dim wrong = 0
dim head_prediction As String = ""
dim head_truth As String = ""

for i = 0 to truth.length - 1
    if predicted(i) <> truth(i) then wrong += 1

    if i < 10 then
        if i > 0 then
            head_prediction &= ", "
            head_truth &= ", "
        end if

        head_prediction &= predicted(i).ToString("G4")
        head_truth &= truth(i).ToString("G4")
    end if
next

call console.WriteLine()
call console.WriteLine($"voting on the test set: {test.nsamples - wrong}/{test.nsamples} correct, {wrong} wrong")
call console.WriteLine($"first 10 predictions: {head_prediction}")
call console.WriteLine($"first 10 truth      : {head_truth}")
call console.WriteLine($"classes = {String.Join(", ", vote.classes)}, posterior of sample #0 = {String.Join(", ", posterior.Select(Function(v) v.ToString("F4")))}")

' ---------------------------------------------------------------------------
' 5. Which of the four measurements actually matter? (Boruta)
'
'    Every feature is compared with a shuffled shadow copy; features that are
'    not significantly better than the shadows are rejected.
' ---------------------------------------------------------------------------
call console.WriteLine()
call console.WriteLine("Boruta feature selection:")

dim found = ensemble.boruta(train, "species", maxIter:=20, estimators:=20, seed:=42)

for i = 0 to found.featureNames.length - 1
    call console.WriteLine($"  {found.featureNames(i),-6}{found.decisions(i),-12}Z = {found.zScores(i),8:F3}   importance = {found.importances(i),8:F3}")
next

call console.WriteLine($"  selected: {String.Join(", ", found.selected)}")

' ---------------------------------------------------------------------------
' 6. Persist the voting model as a manifest + csv bundle, then load it back
' ---------------------------------------------------------------------------
dim model_dir = ensemble.save(vote, here("models/vote"))
dim restored = ensemble.load(model_dir)

call console.WriteLine()
call console.WriteLine($"model bundle: {model_dir}")
call console.WriteLine($"restored accuracy: {ensemble.accuracy(restored, test, "species"):F4} (voting = {ensemble.accuracy(vote, test, "species"):F4})")

' ---------------------------------------------------------------------------
' 7. A small report about the run
' ---------------------------------------------------------------------------
dim doc = report.document("Ensemble learning on bezdek-Iris", "sciBASIC standard library")

call doc.add(report.heading("1. Dataset"))
call doc.add(report.paragraph($"{subset.nsamples} samples x {subset.nfeatures} features, two classes ({species(1)} vs {species(2)}); train = {train.nsamples}, test = {test.nsamples}."))
call doc.add(report.heading("2. Integrators"))
call doc.add(report.table(New String() {"integrator", "train accuracy", "test accuracy", "base models"}, New String()() {
    New String() {"voting", ensemble.accuracy(vote, train, "species").ToString("F4"), ensemble.accuracy(vote, test, "species").ToString("F4"), vote.baseModels.ToString()},
    New String() {"bagging", ensemble.accuracy(bag, train, "species").ToString("F4"), ensemble.accuracy(bag, test, "species").ToString("F4"), bag.baseModels.ToString()},
    New String() {"stacking", ensemble.accuracy(stack, train, "species").ToString("F4"), ensemble.accuracy(stack, test, "species").ToString("F4"), stack.baseModels.ToString()}
}))
call doc.add(report.heading("3. Boruta feature selection"))

dim boruta_rows As New List(Of String())

for i = 0 to found.featureNames.length - 1
    call boruta_rows.Add(New String() {
        found.featureNames(i),
        found.decisions(i),
        found.zScores(i).ToString("F3"),
        found.importances(i).ToString("F3")
    })
next

call doc.add(report.table(New String() {"feature", "decision", "Z score", "importance"}, boruta_rows.ToArray))
call doc.add(report.heading("4. Model bundle"))
call doc.add(report.paragraph($"The voting model is saved as `manifest + csv` in `{model_dir}` and reloads as a plain classifier."))

call console.WriteLine("md  : " & doc.save(here("ensemble.md")))
call console.WriteLine("html: " & doc.save(here("ensemble.html")))

call console.WriteLine("done: ensemble")
