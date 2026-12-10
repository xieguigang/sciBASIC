import stdlib from '../.nuget/net10.0/stdlib.dll';

const train = stdlib.ml.gaussianClusters(50, 8, 2024);
console.log('samples=' + train.nsamples + ' features=' + train.nfeatures);

const vote = stdlib.ensemble.voting(train, 'class', ['bayes', 'svm']);
console.log('model: ' + vote);
console.log('accuracy=' + stdlib.ensemble.accuracy(vote, train));

const net = stdlib.torch.sequential([
  stdlib.torch.linear(8, 16), stdlib.torch.relu(), stdlib.torch.linear(16, 3)
]);
console.log('net: ' + net);
const report = stdlib.torch.train(net, train, 'class', 40, 24, 0.01);
console.log('report: ' + report);
