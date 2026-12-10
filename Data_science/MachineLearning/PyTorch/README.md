# Microsoft.VisualBasic.MachineLearning.PyTorch

A PyTorch style autograd and neural network API for sciBASIC#, running on the framework tensor backend.

## Features

- tape based autograd with `Variable`, `Parameter` and topologically ordered backward closures
- `torch.nn` layers with PyTorch identical parameter names and weight layouts: Linear, Conv2d, MaxPool2d, Embedding, LayerNorm, Dropout, Softmax, LogSoftmax and the ReLU / LeakyReLU / ELU / GELU / Sigmoid / Tanh activations
- `Sequential`, `ModuleList` and `functional` containers mirroring the PyTorch module tree
- SGD, Adam and AdamW optimizers with gradient zeroing and parameter discovery
- `CrossEntropyLoss` and `MSELoss` criteria
- `.pt` archive reader and writer (zip serialization format) plus legacy `torch.save` support
- `state_dict` round-tripping that preserves element dtype and `requires_grad`
