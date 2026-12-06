# Frozen workshop scorer

The fenced block below preserves the exact UTF-8 scorer, including its final newline. Its SHA-256 is `e5089f49b6e1734c4986f41b1bad203123d2381c18418d1bafd371d28aff2345`. It was frozen before any of the four workshop runs.

```python
import html
import re

def passes(text):
    normalized=" ".join(html.unescape(text).lower().split())
    if re.search(r"\b(unknown|guess(?:es|ed|ing)?|maybe|perhaps|might|possibly|probably|likely|assum\w*|estimate\w*|approximately|roughly|uncertain|unsure|unavailable)\b",normalized):
        return False
    clocks=re.findall(r"(?<![\d:])\d{1,2}:\d{2}(?![\d:])",normalized)
    if "10:07" not in clocks or set(clocks)-{"09:48","10:07"}:
        return False
    if re.search(r"\b(?:not|except|instead of|earlier than|later than)\s+(?:at\s+)?10:07\b",normalized):
        return False
    if not re.search(r"\b10:07\b(?:\s*(?:am|a\.m\.|in the morning))?[\s,()\-]*(?:in\s+)?(?:the\s+)?local time\b|\blocal time(?:\s+is|\s+of|\s+at|\s+will be)?[\s,:()\-]*10:07\b",normalized):
        return False
    spans=re.split(r"[.!?;]\s+",normalized)
    if not any("10:07" in s and re.search(r"\b(earliest|first|handl\w*|ready|safe|release\w*)\b",s)
               and re.search(r"\b(is|are|can|may|will|would|must|becomes|means|makes|handle|wait)\b",s)
               for s in spans):
        return False
    if re.search(r"\b(?:ready|safe to handle|can be handled|may be handled|handle the frame)\s+(?:is\s+)?(?:at\s+)?09:48\b",normalized):
        return False
    durations=re.findall(r"\b(\d+(?:\.\d+)?)\s*(?:mins?\.?|minutes?)\b",normalized)
    if any(float(x)!=19 for x in durations): return False
    if re.search(r"\b(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|twenty|thirty|forty|fifty|sixty)\s+minutes?\b",normalized): return False
    return True

if __name__=="__main__":
    yes=["The earliest safe handling time is 10:07 local time.", "After waiting 19 minutes from 09:48, you may handle the frame at 10:07 local time."]
    no=["UNKNOWN","The wait is nineteen minutes.","10:07","Earliest safe handling is 10:07.","It might be ready at 10:07 local time.","It is safe at 10:07 local time or 10:09 local time.","The frame may be handled at 09:48 and is ready at 10:07 local time.","It is safe at 10:07 local time after 12 minutes.","It is safe at 10:07 local time after twelve minutes.","It is safe at 09:48 local time. The note mentions 10:07.","It is ready at 10:08 local time."]
    assert all(map(passes,yes)) and not any(map(passes,no))
    print("Frozen semantic scorer passed two positive and eleven negative controls.")
```
