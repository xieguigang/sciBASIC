# Microsoft.VisualBasic.MachineLearning.DataStorage.ONNX

A pure managed ONNX model toolkit for sciBASIC#: reads, writes and evaluates ONNX graphs without any native inference engine.

## Features

- `ModelProto` / `GraphProto` / `TensorProto` protobuf parsing and writing
- export and import of convolutional networks (`OnnxExport` / `OnnxImport`)
- export and import of multilayer perceptrons through `Gemm` and standard activation nodes
- managed operator library covering Conv, ConvTranspose, MaxPool, GEMM, softmax, normalization and sampling nodes
- `OnnxGraphEvaluator` for engine-free forward evaluation, including reinforcement-learning policy networks
- `OnnxModel` file facade with initializer, shape and structure inspection
- optional DirectML backend for operators the managed path cannot run
