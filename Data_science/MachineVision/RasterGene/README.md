# Microsoft.VisualBasic.MachineVision.RasterGene

An RGB variational autoencoder for bitmap generation built on the sciBASIC# CNN layers, with ONNX weight interchange.

## Features

- convolutional VAE over channel-last `[N, H, W, 3]` image tensors with pixel values in `[0, 1]`
- configurable latent dimension and encoder/decoder filter counts with model persistence
- bitmap to tensor conversion and montage preview helpers
- ONNX export under a fixed parameter naming and weight layout contract
- ONNX import that reconstructs the generative model from an exported graph
