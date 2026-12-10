import stdlib from '../../../../.nuget/net10.0/stdlib.dll';
import stdio from '../../../../.nuget/net10.0/stdio.dll';

// ============================================================================
//  Ensemble learning tutorial — the njs twin of ensemble.vb
//
//  bezdekIris.csv -> NumericTable -> train / test split
//   -> ensemble.voting / bagging / stacking (classification)
//   -> ensemble.boruta feature selection
//   -> model bundle (manifest + csv) -> md report
//
//  The three integrators answer the same question in different ways:
//      voting   : several different algorithms vote (soft voting = mean posterior)
//      bagging  : one algorithm, trained on bootstrap resamples of the samples
//      stacking : base models feed out-of-fold predictions to a meta learner
// ============================================================================

// stdlib returns plain CLR arrays (no Array.prototype methods), so slice and
// join them manually
function head(values, count) {
    const out = [];

    for (let i = 0; i < count && i < values.length; i++) {
        out.push(values[i]);
    }

    return out;
}

function list(values, format) {
    const out = [];

    for (let i = 0; i < values.length; i++) {
        out.push(format ? format(values[i]) : String(values[i]));
    }

    return out.join(', ');
}

const file = here('../../data/bezdekIris.csv');

// ---------------------------------------------------------------------------
// 1. load the iris table; the species name lives in the row names
// ---------------------------------------------------------------------------
const dataset = stdio.read.csv(file, ['D1', 'D2', 'D3', 'D4']);
const names = stdlib.table.rowNames(dataset);
const species = [];
const labels = [];
const keep = [];

for (let i = 0; i < names.length; i++) {
    let index = species.indexOf(names[i]);

    if (index < 0) {
        species.push(names[i]);
        index = species.length - 1;
    }

    labels.push(index + 1);

    // keep versicolor + virginica, drop the trivially separable setosa
    if (index >= 1) keep.push(i);
}

stdlib.table.setLabel(dataset, 'species', labels);

const subset = stdlib.table.rows(dataset, keep);

console.log(`dataset: ${subset.nsamples} samples x ${subset.nfeatures} features, ` +
            `classes: ${species[1]} vs ${species[2]}`);

// ---------------------------------------------------------------------------
// 2. train / test split — every 5th sample is held out
// ---------------------------------------------------------------------------
const trainIndex = [];
const testIndex = [];

for (let i = 0; i < subset.nsamples; i++) {
    if (i % 5 == 0) testIndex.push(i);
    else trainIndex.push(i);
}

const train = stdlib.table.rows(subset, trainIndex);
const test = stdlib.table.rows(subset, testIndex);

console.log(`split  : train = ${train.nsamples}, test = ${test.nsamples}`);
console.log(`classifiers: ${list(stdlib.ensemble.classifiers())}`);

// ---------------------------------------------------------------------------
// 3. the three integrators
// ---------------------------------------------------------------------------
const learners = ['logistic', 'svm'];
const vote = stdlib.ensemble.voting(train, 'species', learners);
const bag = stdlib.ensemble.bagging(train, 'species', 'svm', 10);
const stack = stdlib.ensemble.stacking(train, 'species', learners, 'logistic', 5);

console.log('');
console.log('integrator  train     test      base models');
console.log(`voting      ${stdlib.ensemble.accuracy(vote, train, 'species').toFixed(4)}    ` +
            `${stdlib.ensemble.accuracy(vote, test, 'species').toFixed(4)}    ${vote.baseModels}`);
console.log(`bagging     ${stdlib.ensemble.accuracy(bag, train, 'species').toFixed(4)}    ` +
            `${stdlib.ensemble.accuracy(bag, test, 'species').toFixed(4)}    ${bag.baseModels}`);
console.log(`stacking    ${stdlib.ensemble.accuracy(stack, train, 'species').toFixed(4)}    ` +
            `${stdlib.ensemble.accuracy(stack, test, 'species').toFixed(4)}    ${stack.baseModels}`);

// ---------------------------------------------------------------------------
// 4. per sample prediction and the posterior of the voting model
// ---------------------------------------------------------------------------
const truth = stdlib.table.label(test, 'species');
const predicted = vote.predictTable(test);
const posterior = vote.probability(stdlib.table.matrix(test)[0]);
let wrong = 0;

for (let i = 0; i < truth.length; i++) {
    if (predicted[i] != truth[i]) wrong++;
}

console.log('');
console.log(`voting on the test set: ${test.nsamples - wrong}/${test.nsamples} correct, ${wrong} wrong`);
console.log(`first 10 predictions: ${list(head(predicted, 10), v => v.toFixed(0))}`);
console.log(`first 10 truth      : ${list(head(truth, 10), v => v.toFixed(0))}`);
console.log(`classes = ${list(vote.classes)}, posterior of sample #0 = ` +
            `${list(posterior, v => v.toFixed(4))}`);

// ---------------------------------------------------------------------------
// 5. Boruta feature selection
// ---------------------------------------------------------------------------
console.log('');
console.log('Boruta feature selection:');

const found = stdlib.ensemble.boruta(train, 'species', 20, 20, 0.05, 42);

for (let i = 0; i < found.featureNames.length; i++) {
    console.log(`  ${found.featureNames[i]}     ${found.decisions[i]}   ` +
                `Z = ${found.zScores[i].toFixed(3)}   importance = ${found.importances[i].toFixed(3)}`);
}

console.log(`  selected: ${list(found.selected)}`);

// ---------------------------------------------------------------------------
// 6. model bundle: save as manifest + csv, then reload
// ---------------------------------------------------------------------------
const modelDir = stdlib.ensemble.save(vote, here('models/vote'));
const restored = stdlib.ensemble.load(modelDir);

console.log('');
console.log(`model bundle: ${modelDir}`);
console.log(`restored accuracy: ${stdlib.ensemble.accuracy(restored, test, 'species').toFixed(4)} ` +
            `(voting = ${stdlib.ensemble.accuracy(vote, test, 'species').toFixed(4)})`);

// ---------------------------------------------------------------------------
// 7. a small report about the run
// ---------------------------------------------------------------------------
const doc = stdlib.report.document('Ensemble learning on bezdek-Iris', 'sciBASIC standard library');

doc.add(stdlib.report.heading('1. Dataset'));
doc.add(stdlib.report.paragraph(`${subset.nsamples} samples x ${subset.nfeatures} features, ` +
    `two classes (${species[1]} vs ${species[2]}); train = ${train.nsamples}, test = ${test.nsamples}.`));

doc.add(stdlib.report.heading('2. Integrators'));
doc.add(stdlib.report.table(['integrator', 'train accuracy', 'test accuracy', 'base models'], [
    ['voting', stdlib.ensemble.accuracy(vote, train, 'species').toFixed(4),
        stdlib.ensemble.accuracy(vote, test, 'species').toFixed(4), String(vote.baseModels)],
    ['bagging', stdlib.ensemble.accuracy(bag, train, 'species').toFixed(4),
        stdlib.ensemble.accuracy(bag, test, 'species').toFixed(4), String(bag.baseModels)],
    ['stacking', stdlib.ensemble.accuracy(stack, train, 'species').toFixed(4),
        stdlib.ensemble.accuracy(stack, test, 'species').toFixed(4), String(stack.baseModels)]
]));

doc.add(stdlib.report.heading('3. Boruta feature selection'));

const borutaRows = [];

for (let i = 0; i < found.featureNames.length; i++) {
    borutaRows.push([found.featureNames[i], found.decisions[i],
        found.zScores[i].toFixed(3), found.importances[i].toFixed(3)]);
}

doc.add(stdlib.report.table(['feature', 'decision', 'Z score', 'importance'], borutaRows));

doc.add(stdlib.report.heading('4. Model bundle'));
doc.add(stdlib.report.paragraph('The voting model is saved as `manifest + csv` in `' + modelDir +
    '` and reloads as a plain classifier.'));

console.log('md  : ' + doc.save(here('ensemble.md')));
console.log('html: ' + doc.save(here('ensemble.html')));

console.log('done: ensemble');
