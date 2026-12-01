# 上游源码归属

WillowTwoSave 来自 Gibbed.Borderlands2 的 1.0.46 提交 e2a9b46ffb14ff95488653861fd696418e1646e1，CRC32.cs 来自其 Gearbox 子模块 cdb03b048e4989c2272162ebc40f5f34f14712fd。源文件保持不变，保留各自版权声明与 zlib 许可。

新项目的 PcSaveReader / BoundedHuffman 参考上游 SaveFile.cs 与 Huffman/Decoder.cs 的格式与算法，属于另行标注的修改实现，不是原作者发布的版本。与其同源的实现不作为完全独立的交叉验证。

Experience.cs 来自同一 Gibbed.Borderlands2 提交的 GameInfo/Experience.cs，保持原样；编辑策略在 BasicFieldEditor 中将开放范围限制为基础等级，不继承该上游类的 80 级开放上限。
