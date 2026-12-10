# 1. Dataset

100 samples x 4 features, two classes (Iris-versicolor vs Iris-virginica); train = 80, test = 20.

# 2. Integrators

| integrator | train accuracy | test accuracy | base models |
| --- | --- | --- | --- |
| voting | 0.9750 | 0.9500 | 2 |
| bagging | 0.9875 | 0.9500 | 10 |
| stacking | 0.9875 | 0.9500 | 2 |

# 3. Boruta feature selection

| feature | decision | Z score | importance |
| --- | --- | --- | --- |
| D1 | Confirmed | 1.055 | 0.033 |
| D2 | Rejected | -0.239 | 0.001 |
| D3 | Confirmed | 0.966 | 0.142 |
| D4 | Confirmed | 1.912 | 0.166 |

# 4. Model bundle

The voting model is saved as `manifest + csv` in `G:\GCModeller\src\runtime\sciBASIC#\tutorials\VBS\scripts\ensemble\models\vote` and reloads as a plain classifier.