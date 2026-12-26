"""E17 改动抢杀和协防阈值，检查留观室清场与回营药量。"""

from pathlib import Path

from playwright.sync_api import Page, expect, sync_playwright


PAGE = Path(__file__).resolve().parents[2] / "docs/tmp/战斗推演/医院行动三类公式试算.html"


def compare(page: Page) -> None:
    page.goto(PAGE.as_uri())
    hp = page.get_by_label("怪物生命")
    position = page.get_by_label("怪物站位")
    chance = page.locator("#firstOut .stats > div").filter(has_text="首动机会").locator("strong")
    expect(hp).to_have_value("26")
    expect(position).to_have_value("2A")
    expect(chance).to_have_text("0%")
    hp.fill("27")
    expect(chance).to_have_text("100%")
    page.get_by_role("button", name="缠斗 · H02").click()
    expect(position).to_be_disabled()
    expect(hp).to_have_value("26")
    expect(chance).to_have_text("55.03%")
    hp.fill("27")
    expect(chance).to_have_text("60.32%")

    page.get_by_role("button", name="撕咬 10 / 22").click()
    risk = page.get_by_label("受击前感染")
    outcome = page.locator("#strikeOut .stats > div").filter(has_text="本击结果").locator("strong")
    guarded = page.get_by_role("row", name="个人招架＋协防")
    expect(risk).to_have_value("90")
    expect(outcome).to_have_text("存活")
    expect(guarded.get_by_role("cell")).to_have_text(["个人招架＋协防", "6", "4", "9", "99%", "91%"])
    risk.fill("91")
    expect(outcome).to_have_text("转敌")
    expect(guarded.get_by_role("cell", name="转敌", exact=True)).to_be_visible()

    rush = page.get_by_role("row", name="破片抢攻")
    safe = page.get_by_role("row", name="双晕续战")
    expect(rush).to_contain_text("6 手")
    expect(rush).to_contain_text("缺 1 瓶")
    expect(safe).to_contain_text("8 手")
    expect(safe).to_contain_text("可返，余 2")
    page.get_by_role("button", name="两人都在转敌线").click()
    for plan, member in [("破片抢攻", "阿洛"), ("先杀前排", "林岚"), ("单晕喷吐", "阿洛")]:
        row = page.get_by_role("row", name=plan)
        expect(row).to_contain_text("中止")
        expect(row).to_contain_text(member + "转敌")
    expect(safe).to_contain_text("8 手")
    expect(safe).to_contain_text("无人受击")
    expect(safe).to_contain_text("缺 1 瓶")
    page.get_by_label("剩余药瓶").fill("3")
    expect(safe).to_contain_text("可返，余 0")
    widths = page.evaluate("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]")
    assert widths[0] <= widths[1], widths


def main() -> None:
    with sync_playwright() as pw:
        browser = pw.chromium.launch()
        try:
            for width, height in [(1280, 720), (360, 780)]:
                page = browser.new_page(offline=True, viewport={"width": width, "height": height})
                errors = []
                page.on("pageerror", lambda error: errors.append(str(error)))
                compare(page)
                assert not errors, errors
                page.close()
                print(f"E17 PASS · {width}×{height} 抢杀、协防、转敌与回程药量。")
        finally:
            browser.close()


if __name__ == "__main__":
    main()
