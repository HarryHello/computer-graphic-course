// 本地填写时将本文件复制为 info.typ，每位成员对应一条记录。
#let member(name, stdid: "待填写", role: "待填写", contribution: "待填写", reflection: [待填写个人阅读收获。]) = (
  name: name, stdid: stdid, role: role, contribution: contribution, reflection: reflection,
)

#let info = (
  group: "第 X 组",
  date: "2026 年",
  members: (
    member("成员一", contribution: "≈16.67%"),
    member("成员二", contribution: "≈16.67%"),
    member("成员三", contribution: "≈16.67%"),
    member("成员四", contribution: "≈16.67%"),
    member("成员五", contribution: "≈16.67%"),
    member("成员六", contribution: "≈16.67%"),
  ),
)
