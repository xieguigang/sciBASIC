# sciBASIC# Standard Library

A shared standard library api for the **VBS** (`vs_solutions\VBS`) and **NJS**
(`vs_solutions\NJS`) scripting hosts. Both engines drive the very same api, so a
script written against `stdlib` / `stdio` runs unchanged on either of them.

```
libs/
├── stdio/    data file io          (read.* / write.*)
└── stdlib/   data science api      (table / fit / stats / cluster / dimreduce /
                                     plot / net / report / nlp / ml / cuda / lapack /
                                     ensemble / torch)
```

The assemblies are built into `sciBASIC#\.nuget\net10.0\` (the `vbs.exe` folder).

---

## 1. Using the libraries from a script

### VBS (.vb)

```vbnet
#include "stdlib.dll"
#include "stdio.dll"

imports stdlib
imports stdio

dim table = read.csv("iris.csv", columns:={"D1", "D2", "D3", "D4"})
dim model = fit.linear(table, "y")

call console.WriteLine($"R2 = {model.r2}, RMSE = {model.rmse}")
call console.WriteLine(plot.save(plot.scatter(x, y, title:="demo"), here("demo.png")))
call write.csv(table, here("result.csv"))
```

`#include` resolves the dll through the script folder → `vbs.exe` folder →
`libs` folders, so the two names above are enough — no transitive `#include` is
required, because the public api only exposes types of the standard library
itself (`NumericTable` lives in the engine's `Microsoft.VisualBasic.Runtime`
assembly, which every script already references).

### NJS (.js)

```javascript
import stdlib from '../../../../.nuget/net10.0/stdlib.dll';
import stdio from '../../../../.nuget/net10.0/stdio.dll';

const table = stdio.read.csv('iris.csv', ['D1', 'D2', 'D3', 'D4']);
const model = stdlib.fit.linear(table, 'y');

console.log(`R2 = ${model.r2}, RMSE = ${model.rmse}`);
console.log(stdlib.plot.save(stdlib.plot.scatter(x, y, null, 'demo'), 'demo.png'));
```

`import <namespace> from '<dll>'` is the LiteJs CLR namespace import: the alias
receives the **public types** of the namespace, so `stdlib.fit` is the `fit`
module and `stdlib.fit.linear(...)` its static members.

Both hosts resolve the dependency tree of an imported dll automatically (managed
assemblies by simple name, native ones through `runtimes/*/native`).

---

## 2. Api rules

The script bridge converts `Double()`, `Double()()`, `String()`, primitives,
`NumericTable` and library-owned classes — **not** `IEnumerable(Of T)`, generics,
`ByRef` or delegates. Every public member therefore follows these rules:

- parameters and return values are arrays / primitives / `NumericTable` /
  `FitModel`, `PlotImage`, `Graph`, `ClusterTree`, `TestResult`, …
- no `Using` / `Dispose` is required: plotting returns a `PlotImage` and
  `plot.save(image, file)` writes and releases it
- functions are silent unless asked otherwise; progress output only comes from
  the wrapped analysis libraries
- module names are flat (`stdlib.fit`, not `stdlib.science.fit`), because the
  LiteJs namespace import does not recurse into sub namespaces

---

## 3. stdio — data file io

All table readers return a `NumericTable` (row names + feature columns +
`label:` prefixed label columns) and all writers accept one.

| Module | Functions |
| --- | --- |
| `read` | `csv(file, columns?, rowHeader?, strict?)`, `tsv(...)`, `table(file, delimiter, ...)`, `xlsx(file, sheet)` / `xlsx(file, index)`, `sheetNames(file)`, `arff(file)`, `json(file)`, `text(file)`, `lines(file)`, `mnist(images, labels, limit?)`, `fieldNames(prefix, n, start?, sep?)` |
| `write` | `csv(table, file)`, `tsv(table, file)`, `table(table, file, delimiter)`, `xlsx(table, file, sheetName)` / `xlsx(tables, file, sheetNames)`, `arff(table, file)`, `json(value, file)`, `text(value, file)`, `lines(values, file)` |

Writers create the target folder, return the absolute path and throw a
`FileNotFoundException` / `IOException` with the path in the message on failure.

```vbnet
dim t = read.csv("bezdekIris.csv", columns:={"D1", "D2", "D3", "D4"})
call write.xlsx(t, here("iris.xlsx"), "iris")
```

---

## 4. stdlib

### 4.1 `table` — the unified 2D table

```
fromRows(rowNames, features, featureNames?)   fromColumns(featureNames, columns, rowNames?)
fromMatrix(matrix, rowNames?, featureNames?)  matrix(t) / feature(t, name) / label(t, name)
labelAt(t, index) / classLabelAt(t, index)    labels(t) / labelNames(t) / featureNames(t) / rowNames(t)
setLabel(t, name, values) / setClassLabel(t, name, values) / classLabels(t, name?)
columns(t, names) / rows(t, indices) / slice(t, start, count) / clone(t)
uniqueRowNames(t, prefix?) / hasUniqueRowNames(t) / names(prefix, n, start?, sep?)
```

`table.names("p", 3)` → `p_1, p_2, p_3` — the standard library replacement of the
VBS `fieldname` magic.

### 4.2 `fit` — regression

```
linear(x, y) / linear(t, y?)      poly(x, y, degree) / poly(t, degree, y?)
linearWeighted(x, y, w)           ridge(t, y?, lambda?)      elasticNet(t, alpha, l1Ratio, y?)
lma(t, y?)                        predict(model, x) / predict(model, features)
predictTable(model, t, name?)     setPrediction(t, model, withResidual?, y?)
```

Every entry returns a `FitModel` with `kind / r2 / rmse / sse / slope /
intercept / coefficients / featureNames / formula / residuals / lambda / alpha /
l1Ratio` plus `predict(x)`, `predictAll(features)` and `GetY(x)`.

### 4.3 `stats` and `lapack`

```
mean / sum / min / max / variance / sd / median / quantile / cor / cov
describe(x) → Dictionary        summary(t) → NumericTable
t_test(x, y, alpha?)            t_test_one(x, mu?, alpha?)      chisq(observed, expected?)
```

`t_test` / `t_test_one` return a `TestResult` (`statistic / pvalue / df / mean /
meanX / meanY / alpha / significant`), `chisq` a `ChiSquareResult`.

`lapack` = `transpose / multiply / solve / inverse / determinant / identity` on
`Double()()` plus the compatibility `t_test` entry.

### 4.4 `cluster` and `dimreduce`

```
kmeans(t, k, threads?, seed?)         distanceMatrix(t)
hca(dist) → ClusterTree               hcut(dist, k) / hcutByDistance(dist, threshold)
leafCount(tree) / leafs(tree) / children(tree) / totalDistance(tree)
clusterSizes(labels)                  crossTable(truth, labels)
```

`hca` / `hcut` take the **distance matrix** produced by `distanceMatrix`
(`kmeans` takes the feature table directly). `kmeans` resets the RNG with
`seed` (default 13), so clustering is reproducible on both engines.

```
pcaScore(t, maxPC?) / pcaLoading(t, maxPC?)      umap(t, dims?, neighbors?)
tsne(t, dims?, perplexity?)                      pacmap(t, dims?, neighbors?)
```

All of them return a **new** coordinate table (`dim_1 .. dim_n`) that inherits
the row names and label columns.

### 4.5 `plot` and `net`

```
scatter(x, y, classId?, title?, subtitle?, xLabel?, yLabel?, theme?, size?, dpi?)
line(x, y, classId?, title?, subtitle?, xLabel?, yLabel?, smooth?, theme?, size?, dpi?)
histogram(values, bins?, density?, title?, xLabel?, yLabel?, theme?, size?, dpi?)
heatmap(matrix, rowLabels?, colLabels?, title?, palette?, showValues?, theme?, size?, dpi?)
save(image, file) → path              register()
```

`theme` is `nature` (default) / `light` / `dark` / `science` / `grayscale`;
`palette` is `plasma` (default) / `viridis` / `inferno` / `magma` / `turbo` / …
The raster driver is registered automatically; `save` picks the format from the
extension (png / jpg / bmp / svg / pdf).

```
net.create() → Graph
net.addNode(g, label, x?, y?, size?)        net.addEdge(g, u, v, weight?)
net.hola(g)                                 net.nodeCount / edgeCount / bendCount
net.coordinates(g) → NumericTable           net.draw(g, file, size?, drawBends?, ...)
```

`Graph` also carries the same operations as methods (`g.addNode(...).addEdge(...)`).

### 4.6 `report` — data reports

The content model is the Core `Block` type, so one document renders to every
supported format:

```vbnet
dim doc = report.document("Linear regression report", "sciBASIC", toc:=False)
call doc.add(report.heading("1. Dataset"))
call doc.add(report.paragraph("100 samples of one feature column."))
call doc.add(report.table(New String() {"model", "R2"}, New String()() {New String() {"linear", "0.9988"}}))
call doc.add(report.tableOf(dataset))
call doc.add(report.image(here("figure.png"), "scatter"))
call doc.add(report.code("y = 2x + 3", "text"))

call doc.save(here("report.md"))     ' .md / .html / .txt
call doc.save(here("report.docx"))   ' .docx / .pdf / .rtf / .xps / .oxps
```

Block factories: `heading / paragraph / code / list / blockquote / hr / raw /
link / image / math / table / tableOf / definitions / tasklist / footnote`;
renderers: `markdown(blocks)`, `html(blocks, title?)`, `plainText(blocks)`,
`render(blocks, file, title?, author?, toc?)`.

> An image block needs a real file on disk — draw the figure first
> (`plot.save`) and pass its path, so the binary formats can embed it.

### 4.7 `nlp`

```
tokenize(text, pattern?)        vocabulary(docs, pattern?)       tfidfMatrix(docs)
tfidfTable(docs)                word2vec(text, vectorSize?, method?, freqThreshold?, window?, threads?, seed?)
similarWords(text, query, vectorSize?, method?, topN?)
```

`tfidfTable` returns the n×n squared-distance matrix as a table (rows/cols =
`doc_i`), `word2vec` returns a table whose row names are the tokens.

### 4.8 `ml` and `cuda`

```
gaussianClusters(perClass?, dims?, seed?)       syntheticDigits(perClass?, seed?)
accuracy(pred, truth)                           confusion(pred, truth)
backendName() / useCuda() / cudaMinGpuElements() / cudaMinGemmElements()
cudaKernelFailures() / cudaLastError()          cnnOperatorTable()
cnnTrain(images, labels, seed?, passes?, samples?, useCuda?)
cnnTrainTable(t, labelName?, seed?, passes?, samples?, useCuda?)
snnTrain(perClass?, epochs?, seed?, hidden?, timeSteps?, batchSize?, testPerClass?)
sparkline(values) / raster(frames, rows)
```

```
cuda.available() / deviceName() / diagnostics()        cuda.makeMatrix(rows, cols, seed?)
cuda.compile(method, name?) → CudaKernel                cuda.toMatrix / preview / maxError
cuda.selfCheck(kernel, args, expected) → String         cuda.createEngine() → CudaSession
cuda.buffer(values) / bufferSize(n) → CudaBuffer        cuda.read(buf) / readDouble(buf)
cuda.launch1D(kernel, session, n, blockSize, output, ...args)
cuda.launch2D(kernel, session, rows, cols, tile, output, ...args)
```

`cuda` is the **generic** IL → CUDA plumbing: it contains no algorithm at all. The device code
lives in the caller's own VB.NET type as plain `Shared` functions (no CUDA concept), and
`cuda.compile(method)` decompiles one of them into a `.cu` kernel through ILCuda:

```vbnet
public class MyKernels
    ' i is the thread index, x is a buffer, cols is a scalar
    public shared function RowSum(x as single(), cols as integer, i as integer) as single
        dim s as single = 0
        for k = 0 to cols - 1
            s += x(i * cols + k)
        next
        return s
    end function
end class

dim kernel = cuda.compile(GetType(MyKernels).GetMethod("RowSum"))
call kernel.register()                       ' before the engine compiles the sources
dim session = cuda.createEngine()
dim x = cuda.buffer(values)
dim out = cuda.bufferSize(rows)
call cuda.launch1D(kernel, session, rows, 256, out, x, cols)
call cuda.synchronize(session)
dim sums = cuda.read(out)
```

`CudaKernel` / `CudaBuffer` / `CudaSession` are the library's own façades, so a script only needs
`#include "stdlib.dll"` — it never references ILCuda directly.

> Device function shape matters for the IL decompiler: keep a **single exit**. A
> `if ... then local = value` statement (an incomplete if) cannot be decompiled — assign the
> result in both branches of a full if/else instead, or return early inside the if (which is
> supported). See `tutorials\VBS\scripts\cuda\cuda.vb`.

> The JavaScript side of the same idea lives in `cuda\JsCuda` (`JsCudaHost.translate(fn)` turns a
> **JavaScript function** into a kernel of the same shape).

### 4.9 `ensemble` — ensemble learning and feature selection

```
classifiers() / regressors() / algorithms()          taskOf(t, labelname?)
voting(t, labelname?, learners?, weights?, soft?)
bagging(t, labelname?, learner?, modelCount?, ratio?, seed?)
stacking(t, labelname?, learners?, meta?, folds?, seed?)
votingRegressor(t, labelname?, learners?, weights?)
baggingRegressor(t, labelname?, learner?, modelCount?, ratio?, seed?)
stackingRegressor(t, labelname?, learners?, meta?, folds?, seed?)
train(t, kind?, task?, labelname?, learners?, meta?, modelCount?, folds?, seed?)
accuracy(model, t, labelname?)            rmse(model, t, labelname?)
save(model, dir) → path                   load(dir) → EnsembleModel
boruta(t, labelname?, maxIter?, estimators?, alpha?, seed?, task?, twoStepCorrection?)
```

Base learners are picked **by name** (`classifiers()` / `regressors()` list them), so a script never
touches a CLR type: `logistic` / `svm` / `bayes` / `xgboost` for classification and `forest` / `bayes`
/ `svm` / `ridge` / `mlr` / `lasso` / `xgboost` for regression. `logistic` is binary-only; use `bayes`
or `svm` for multi-class data. The task is inferred from the label column (`auto`): an integer-like
label column with at most 10 distinct values means classification.

```vbnet
dim vote = ensemble.voting(table, "class", learners:={"bayes", "svm"})
call console.WriteLine($"accuracy = {ensemble.accuracy(vote, table)}")

' model bundle (manifest + csv) that reloads as a plain predictor
dim dir = ensemble.save(vote, here("models/vote"))
dim restored = ensemble.load(dir)
```

`EnsembleModel`: `kind`, `task`, `classes`, `learners`, `baseModels`, `featureWidth`,
`predict(x)`, `probability(x)`, `predictBatch(x)`, `predictTable(t)`, `save(dir)`, `describe()`.

`BorutaResult`: `selected` (confirmed feature names), `decisions`, `support`, `ranking`, `zScores`,
`importances`, `iterations`, `task`, `confirmedCount`, `table()` (a result table), `select(t)`
(project the confirmed columns).

> Every entry point has a `...Matrix` twin taking `(x, y)` / `(x, y, featureNames)` instead of a table
> (`votingMatrix`, `baggingMatrix`, `stackingMatrix`, `borutaMatrix`, `accuracyMatrix`, `rmseMatrix`, …).
> They exist for the **Lua** host, which turns a `NumericTable` into a plain Lua table; there, build the
> arguments with `table.matrix(t)` and `table.label(t, "class")` or pass Lua tables directly.

### 4.10 `torch` — PyTorch-compatible networks

```
layers()
linear(in, out, bias?)                conv2d(in, out, k, stride?, padding?, bias?)
maxPool2d(k, stride?, padding?)       embedding(numEmbeddings, dim)
relu() leakyRelu(slope?) elu(alpha?) gelu() sigmoid() tanh()
softmax(axis?) logSoftmax(axis?) flatten(start?, end?) identity() dropout(p?) layerNorm(shape, eps?)
sequential(layer, ...) → TorchModel   sequential({layer, ...}) → TorchModel
train(model, t, labelname?, epochs?, batchSize?, lr?, optimizer?, seed?, weightDecay?)
trainMatrix(model, x, y, ...)         accuracy(model, t, labelname?)    accuracyMatrix(model, x, y)
probability(model, x)                 predictLabel(model, x)            predictTable(model, t)
save(model, file) → path              load(file) → TorchState            loadInto(model, file, strict?)
```

Layer names, parameter names (`0.weight`, `2.bias`) and weight layouts match `torch.nn`, so `save()`
produces a `.pt` file that Python `torch.load` accepts, and `loadInto()` reads checkpoints written by
PyTorch. `optimizer` is `adam` (default) / `adamw` / `sgd`; training uses cross-entropy loss and
encodes the label column internally, so predictions come back as the original label values.

```vbnet
dim net = torch.sequential(torch.linear(8, 16), torch.relu(), torch.linear(16, 3))
dim report = torch.train(net, table, "class", epochs:=200, learningRate:=0.01)

call console.WriteLine($"loss = {report.loss}, accuracy = {report.accuracy}")
call console.WriteLine(torch.save(net, here("mlp.pt")))

' inspect / restore a checkpoint
dim state = torch.load(here("mlp.pt"))
call console.WriteLine($"{state.count} tensors, 0.weight = {join(state.shape("0.weight"))}")
call torch.loadInto(net, here("mlp.pt"), strict:=True)
```

```javascript
const net = stdlib.torch.sequential(
  stdlib.torch.linear(8, 16), stdlib.torch.relu(), stdlib.torch.linear(16, 3));

const report = stdlib.torch.train(net, table, 'class', 200, 32, 0.01);
console.log('loss=' + report.loss + ' accuracy=' + report.accuracy);
```

`TorchModel`: `layerCount`, `parameterCount`, `parameterNames()`, `summary()`, `classes`, `inputSize`.
`TorchState`: `count`, `names`, `shape(name)`, `dtype(name)`, `values(name)`, `summary()`.

---

## 5. Tutorials

`tutorials\VBS\scripts\<demo>\` holds a `<demo>.vb` (VBS) and a `<demo>.js`
(NJS) version of every demo; both use only `stdlib` / `stdio`, produce the same
stdout and write the same result files. See
[`tutorials\VBS\readme.md`](../../tutorials/VBS/readme.md).

---

## 6. Build

```bat
cd G:\GCModeller\src\runtime\sciBASIC#
dotnet build vs_solutions\libs\stdio\stdio.vbproj  -c Release
dotnet build vs_solutions\libs\stdlib\stdlib.vbproj -c Release
dotnet build vs_solutions\VBS\VBS.vbproj            -c Release
dotnet build vs_solutions\NJS\NJS.vbproj            -c Release
```
