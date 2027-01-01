# The Engine's form layouts

The places and sizes of the boxes in the forms are Cobalt's, by Joey (cubicrootofi), used with the author's approval (Ahmed,
2027-01-01: "I need UI", "we should be smart not doing everything one by one"). The boxes, their words and what they save are ours.

```
python -I tools/forms/bring.py <cobalt-form-layouts.json>
```

writes the table `joeyForms` between the "forms:" marks in `viewer.html`; don't edit it by hand. The file has one text per form of
Cobalt: `title|width|height`, then one line per box, `kind|line of its group|x|y|width|height|words`.

`jlDress` in `viewer.html` runs for every form that opens. It finds the layout with the same title, puts each of our boxes where his
stands (by its words, or by the words before it on the row), and lets a group with rows of its own keep them. A form that can't be
fitted without two things standing on each other, or that holds too much his has not, stays as it was; `d.jlWhy` says why. To look at
a form without his places, set `jlOn = false` in the browser's console.

A form that can't take his layout keeps ours with his sizes and spacing (`jlOwn`, class `jlown`): boxes and buttons 23 high, OK and Cancel
69 wide and 38 apart, groups 6 apart. These are the middle values of his 346 forms. Groups with other words on them are matched in their order.
