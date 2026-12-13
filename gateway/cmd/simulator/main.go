// Command simulator 是模拟器入口；骨架期只提供用法，不产生模拟行为。
package main

import (
	"fmt"
	"os"
)

func main() {
	_, _ = fmt.Fprintln(os.Stdout, "用法：simulator")
	_, _ = fmt.Fprintln(os.Stdout, "模拟器在骨架期只有入口与用法，不产生模拟数据。")
}
