using Xunit;

// Several tests build the same sample; concurrent builds would race on its generated project file.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
