# Utf8StringCs

C# で UTF8 の文字列型を提供するライブラリ。

このリポジトリは開発中の実験的なものであり、現時点では実運用可能かどうかは検証していません。

また、現時点ではコンセプトが実現可能かどうかを示しただけの最低限のものであり、実用的なメソッドなどは実装されていない。

ライブラリの設計・コンセプトについては [design.md](/docs/design.md) を参照。

```cs
using Utf8StringCs;

class Class1
{
    // ref struct ではないため、ref struct の制約を受けない
    public Utf8String Name { get; set; }
}

// u8 リテラルから Utf8String を作成できる
Utf8String s1 = "foo"u8.ToUtf8String();
Utf8String s2 = "bar"u8.ToUtf8String();

// "foobar"
Utf8String s3 = s1 + s2;

// ref struct の制約を受けず、string と同じように使える
var instance = new Class1()
{
    Name = s1,
};
```
