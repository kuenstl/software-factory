# YamlDotNet (milestone 3)

`YamlDotNet` 18.1.0 (MIT, published 2026-06-26, targets net10.0), used only in
`FactoryConfigLoader`: `new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build().Deserialize<T>(text)`.
Checked by the tests: unknown keys throw `YamlException` (no `IgnoreUnmatchedProperties`),
and `YamlException.Start.Line` is 1-based (a syntax error on line 3 reports 3).
