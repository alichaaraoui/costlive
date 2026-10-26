// Demo Building (spec 07 §3) priced with the sample library, Charlotte factor 0.92 and default
// markups, computed with the spec 02 rules: total $9,558,684.20, GFA 44,000 SF, 613 elements,
// 3 unpriced SIP walls. Element ids are illustrative (from 100000), not the fake driver's exact ids.
import type { EstimateDto } from '../../types/contracts'

export const DEMO_PROJECT_ID = '00000000-0000-0000-0000-00000000b001'

export const demoEstimate: EstimateDto = {
  "projectId": "00000000-0000-0000-0000-00000000b001",
  "revision": 1,
  "computedAt": "2026-10-25T14:32:08Z",
  "isSampleData": true,
  "directCost": 7101527.33,
  "markups": [
    {
      "name": "General Conditions",
      "percent": 0.08,
      "amount": 568122.19
    },
    {
      "name": "Contractor OH&P",
      "percent": 0.1,
      "amount": 766964.95
    },
    {
      "name": "Design Contingency",
      "percent": 0.1,
      "amount": 843661.45
    },
    {
      "name": "Escalation",
      "percent": 0.03,
      "amount": 278408.28
    }
  ],
  "totalCost": 9558684.2,
  "grossFloorAreaSf": 44000,
  "costPerSf": 217.24,
  "budget": 9800000,
  "variance": -241315.8,
  "pricedCoverage": 0.9951060358890701,
  "elementCount": 613,
  "divisions": [
    {
      "code": "A10",
      "name": "Foundations",
      "total": 157424.44,
      "lines": [
        {
          "costItemCode": "A1030.10",
          "description": "Slab on grade, 5\"",
          "unit": "SF",
          "quantity": 11000,
          "unitRate": 8.74,
          "total": 99024.2,
          "elementCount": 1,
          "elementIds": [100020],
          "isAllowance": false
        },
        {
          "costItemCode": "A1010.10",
          "description": "Spread footings, cast-in-place",
          "unit": "CY",
          "quantity": 94.81,
          "unitRate": 598,
          "total": 58400.24,
          "elementCount": 20,
          "elementIds": [100000, 100001, 100002, 100003, 100004, 100005, 100006, 100007, 100008, 100009, 100010, 100011, 100012, 100013, 100014, 100015, 100016, 100017, 100018, 100019],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "B10",
      "name": "Superstructure",
      "total": 1257921.45,
      "lines": [
        {
          "costItemCode": "B1010.10",
          "description": "Elevated concrete slab",
          "unit": "SF",
          "quantity": 33000,
          "unitRate": 20.24,
          "total": 687957.6,
          "elementCount": 3,
          "elementIds": [100021, 100022, 100023],
          "isAllowance": false
        },
        {
          "costItemCode": "B1010.60",
          "description": "Concrete beam",
          "unit": "CY",
          "quantity": 391.11,
          "unitRate": 966,
          "total": 389147.73,
          "elementCount": 160,
          "elementIds": [100441, 100442, 100443, 100444, 100445, 100446, 100447, 100448, 100449, 100450, 100451, 100452, 100453, 100454, 100455, 100456, 100457, 100458, 100459, 100460, 100461, 100462, 100463, 100464, 100465, 100466, 100467, 100468, 100469, 100470, 100471, 100472, 100473, 100474, 100475, 100476, 100477, 100478, 100479, 100480, 100481, 100482, 100483, 100484, 100485, 100486, 100487, 100488, 100489, 100490, 100491, 100492, 100493, 100494, 100495, 100496, 100497, 100498, 100499, 100500, 100501, 100502, 100503, 100504, 100505, 100506, 100507, 100508, 100509, 100510, 100511, 100512, 100513, 100514, 100515, 100516, 100517, 100518, 100519, 100520, 100521, 100522, 100523, 100524, 100525, 100526, 100527, 100528, 100529, 100530, 100531, 100532, 100533, 100534, 100535, 100536, 100537, 100538, 100539, 100540, 100541, 100542, 100543, 100544, 100545, 100546, 100547, 100548, 100549, 100550, 100551, 100552, 100553, 100554, 100555, 100556, 100557, 100558, 100559, 100560, 100561, 100562, 100563, 100564, 100565, 100566, 100567, 100568, 100569, 100570, 100571, 100572, 100573, 100574, 100575, 100576, 100577, 100578, 100579, 100580, 100581, 100582, 100583, 100584, 100585, 100586, 100587, 100588, 100589, 100590, 100591, 100592, 100593, 100594, 100595, 100596, 100597, 100598, 100599, 100600],
          "isAllowance": false
        },
        {
          "costItemCode": "B1010.30",
          "description": "Concrete column",
          "unit": "CY",
          "quantity": 165.93,
          "unitRate": 1058,
          "total": 180816.12,
          "elementCount": 80,
          "elementIds": [100361, 100362, 100363, 100364, 100365, 100366, 100367, 100368, 100369, 100370, 100371, 100372, 100373, 100374, 100375, 100376, 100377, 100378, 100379, 100380, 100381, 100382, 100383, 100384, 100385, 100386, 100387, 100388, 100389, 100390, 100391, 100392, 100393, 100394, 100395, 100396, 100397, 100398, 100399, 100400, 100401, 100402, 100403, 100404, 100405, 100406, 100407, 100408, 100409, 100410, 100411, 100412, 100413, 100414, 100415, 100416, 100417, 100418, 100419, 100420, 100421, 100422, 100423, 100424, 100425, 100426, 100427, 100428, 100429, 100430, 100431, 100432, 100433, 100434, 100435, 100436, 100437, 100438, 100439, 100440],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "B20",
      "name": "Exterior Enclosure",
      "total": 1097685.12,
      "lines": [
        {
          "costItemCode": "B2010.30",
          "description": "Exterior wall, brick veneer on backup",
          "unit": "SF",
          "quantity": 12740,
          "unitRate": 34.96,
          "total": 467659.92,
          "elementCount": 9,
          "elementIds": [100026, 100027, 100028, 100031, 100032, 100035, 100036, 100039, 100040],
          "isAllowance": false
        },
        {
          "costItemCode": "B2010.40",
          "description": "Exterior wall, metal panel on studs",
          "unit": "SF",
          "quantity": 9240,
          "unitRate": 38.64,
          "total": 374885.28,
          "elementCount": 6,
          "elementIds": [100029, 100030, 100033, 100034, 100037, 100038],
          "isAllowance": false
        },
        {
          "costItemCode": "B2020.20",
          "description": "Curtain wall, aluminum and glass",
          "unit": "SF",
          "quantity": 1540,
          "unitRate": 87.4,
          "total": 137287.92,
          "elementCount": 1,
          "elementIds": [100025],
          "isAllowance": false
        },
        {
          "costItemCode": "B2020.10",
          "description": "Window, fixed/operable, average",
          "unit": "EA",
          "quantity": 90,
          "unitRate": 1150,
          "total": 103500,
          "elementCount": 90,
          "elementIds": [100271, 100272, 100273, 100274, 100275, 100276, 100277, 100278, 100279, 100280, 100281, 100282, 100283, 100284, 100285, 100286, 100287, 100288, 100289, 100290, 100291, 100292, 100293, 100294, 100295, 100296, 100297, 100298, 100299, 100300, 100301, 100302, 100303, 100304, 100305, 100306, 100307, 100308, 100309, 100310, 100311, 100312, 100313, 100314, 100315, 100316, 100317, 100318, 100319, 100320, 100321, 100322, 100323, 100324, 100325, 100326, 100327, 100328, 100329, 100330, 100331, 100332, 100333, 100334, 100335, 100336, 100337, 100338, 100339, 100340, 100341, 100342, 100343, 100344, 100345, 100346, 100347, 100348, 100349, 100350, 100351, 100352, 100353, 100354, 100355, 100356, 100357, 100358, 100359, 100360],
          "isAllowance": false
        },
        {
          "costItemCode": "B2030.10",
          "description": "Exterior door, storefront",
          "unit": "EA",
          "quantity": 3,
          "unitRate": 4784,
          "total": 14352,
          "elementCount": 3,
          "elementIds": [100268, 100269, 100270],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "B30",
      "name": "Roofing",
      "total": 170016,
      "lines": [
        {
          "costItemCode": "B3010.10",
          "description": "Roof, membrane (TPO/EPDM)",
          "unit": "SF",
          "quantity": 11000,
          "unitRate": 14.72,
          "total": 170016,
          "elementCount": 1,
          "elementIds": [100024],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "C10",
      "name": "Interior Construction",
      "total": 765822.72,
      "lines": [
        {
          "costItemCode": "C1010.10",
          "description": "Partition, gypsum on metal studs",
          "unit": "SF",
          "quantity": 36000,
          "unitRate": 12.88,
          "total": 500774.4,
          "elementCount": 120,
          "elementIds": [100041, 100042, 100043, 100044, 100045, 100046, 100047, 100048, 100049, 100050, 100051, 100052, 100053, 100054, 100055, 100056, 100057, 100058, 100059, 100060, 100061, 100062, 100063, 100064, 100065, 100066, 100067, 100068, 100069, 100070, 100071, 100072, 100073, 100074, 100075, 100076, 100077, 100078, 100079, 100080, 100081, 100082, 100083, 100084, 100085, 100086, 100087, 100088, 100089, 100090, 100091, 100092, 100093, 100094, 100095, 100096, 100097, 100098, 100099, 100100, 100101, 100102, 100103, 100104, 100105, 100106, 100107, 100108, 100109, 100110, 100111, 100112, 100113, 100114, 100115, 100116, 100117, 100118, 100119, 100120, 100121, 100122, 100123, 100124, 100125, 100126, 100127, 100128, 100129, 100130, 100131, 100132, 100133, 100134, 100135, 100136, 100137, 100138, 100139, 100140, 100141, 100142, 100143, 100144, 100145, 100146, 100147, 100148, 100149, 100150, 100151, 100152, 100153, 100154, 100155, 100156, 100157, 100158, 100159, 100160],
          "isAllowance": false
        },
        {
          "costItemCode": "C1020.10",
          "description": "Interior door, single",
          "unit": "EA",
          "quantity": 80,
          "unitRate": 1702,
          "total": 136160,
          "elementCount": 80,
          "elementIds": [100180, 100181, 100182, 100183, 100184, 100185, 100186, 100187, 100188, 100189, 100190, 100191, 100192, 100193, 100194, 100195, 100196, 100197, 100198, 100199, 100200, 100201, 100202, 100203, 100204, 100205, 100206, 100207, 100208, 100209, 100210, 100211, 100212, 100213, 100214, 100215, 100216, 100217, 100218, 100219, 100220, 100221, 100222, 100223, 100224, 100225, 100226, 100227, 100228, 100229, 100230, 100231, 100232, 100233, 100234, 100235, 100236, 100237, 100238, 100239, 100240, 100241, 100242, 100243, 100244, 100245, 100246, 100247, 100248, 100249, 100250, 100251, 100252, 100253, 100254, 100255, 100256, 100257, 100258, 100259],
          "isAllowance": false
        },
        {
          "costItemCode": "C1010.20",
          "description": "Partition, CMU",
          "unit": "SF",
          "quantity": 4480,
          "unitRate": 22.08,
          "total": 103864.32,
          "elementCount": 8,
          "elementIds": [100161, 100162, 100163, 100164, 100165, 100166, 100167, 100168],
          "isAllowance": false
        },
        {
          "costItemCode": "C1020.20",
          "description": "Interior door, double",
          "unit": "EA",
          "quantity": 8,
          "unitRate": 3128,
          "total": 25024,
          "elementCount": 8,
          "elementIds": [100260, 100261, 100262, 100263, 100264, 100265, 100266, 100267],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "C20",
      "name": "Stairs",
      "total": 120888,
      "lines": [
        {
          "costItemCode": "C2010.10",
          "description": "Stair, per flight",
          "unit": "EA",
          "quantity": 6,
          "unitRate": 13340,
          "total": 80040,
          "elementCount": 6,
          "elementIds": [100601, 100602, 100603, 100604, 100605, 100606],
          "isAllowance": false
        },
        {
          "costItemCode": "C2010.20",
          "description": "Railing",
          "unit": "LF",
          "quantity": 240,
          "unitRate": 170.2,
          "total": 40848,
          "elementCount": 6,
          "elementIds": [100607, 100608, 100609, 100610, 100611, 100612],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "C30",
      "name": "Interior Finishes",
      "total": 333849.6,
      "lines": [
        {
          "costItemCode": "C3030.10",
          "description": "Ceiling, acoustic tile",
          "unit": "SF",
          "quantity": 36000,
          "unitRate": 6.9,
          "total": 268272,
          "elementCount": 4,
          "elementIds": [100172, 100174, 100176, 100178],
          "isAllowance": false
        },
        {
          "costItemCode": "C3030.20",
          "description": "Ceiling, gypsum board",
          "unit": "SF",
          "quantity": 6000,
          "unitRate": 10.12,
          "total": 65577.6,
          "elementCount": 4,
          "elementIds": [100173, 100175, 100177, 100179],
          "isAllowance": false
        }
      ]
    },
    {
      "code": "D20",
      "name": "Plumbing",
      "total": 566720,
      "lines": [
        {
          "costItemCode": "D20.ALW",
          "description": "Plumbing allowance",
          "unit": "GSF",
          "quantity": 44000,
          "unitRate": 12.88,
          "total": 566720,
          "elementCount": 0,
          "elementIds": [],
          "isAllowance": true
        }
      ]
    },
    {
      "code": "D30",
      "name": "HVAC",
      "total": 1295360,
      "lines": [
        {
          "costItemCode": "D30.ALW",
          "description": "HVAC allowance",
          "unit": "GSF",
          "quantity": 44000,
          "unitRate": 29.44,
          "total": 1295360,
          "elementCount": 0,
          "elementIds": [],
          "isAllowance": true
        }
      ]
    },
    {
      "code": "D40",
      "name": "Fire Protection",
      "total": 202400,
      "lines": [
        {
          "costItemCode": "D40.ALW",
          "description": "Fire protection allowance",
          "unit": "GSF",
          "quantity": 44000,
          "unitRate": 4.6,
          "total": 202400,
          "elementCount": 0,
          "elementIds": [],
          "isAllowance": true
        }
      ]
    },
    {
      "code": "D50",
      "name": "Electrical",
      "total": 1133440,
      "lines": [
        {
          "costItemCode": "D50.ALW",
          "description": "Electrical allowance",
          "unit": "GSF",
          "quantity": 44000,
          "unitRate": 25.76,
          "total": 1133440,
          "elementCount": 0,
          "elementIds": [],
          "isAllowance": true
        }
      ]
    }
  ],
  "topDrivers": [
    {
      "costItemCode": "B1010.10",
      "description": "Elevated concrete slab",
      "unit": "SF",
      "quantity": 33000,
      "unitRate": 20.24,
      "total": 687957.6,
      "elementCount": 3,
      "elementIds": [100021, 100022, 100023],
      "isAllowance": false
    },
    {
      "costItemCode": "C1010.10",
      "description": "Partition, gypsum on metal studs",
      "unit": "SF",
      "quantity": 36000,
      "unitRate": 12.88,
      "total": 500774.4,
      "elementCount": 120,
      "elementIds": [100041, 100042, 100043, 100044, 100045, 100046, 100047, 100048, 100049, 100050, 100051, 100052, 100053, 100054, 100055, 100056, 100057, 100058, 100059, 100060, 100061, 100062, 100063, 100064, 100065, 100066, 100067, 100068, 100069, 100070, 100071, 100072, 100073, 100074, 100075, 100076, 100077, 100078, 100079, 100080, 100081, 100082, 100083, 100084, 100085, 100086, 100087, 100088, 100089, 100090, 100091, 100092, 100093, 100094, 100095, 100096, 100097, 100098, 100099, 100100, 100101, 100102, 100103, 100104, 100105, 100106, 100107, 100108, 100109, 100110, 100111, 100112, 100113, 100114, 100115, 100116, 100117, 100118, 100119, 100120, 100121, 100122, 100123, 100124, 100125, 100126, 100127, 100128, 100129, 100130, 100131, 100132, 100133, 100134, 100135, 100136, 100137, 100138, 100139, 100140, 100141, 100142, 100143, 100144, 100145, 100146, 100147, 100148, 100149, 100150, 100151, 100152, 100153, 100154, 100155, 100156, 100157, 100158, 100159, 100160],
      "isAllowance": false
    },
    {
      "costItemCode": "B2010.30",
      "description": "Exterior wall, brick veneer on backup",
      "unit": "SF",
      "quantity": 12740,
      "unitRate": 34.96,
      "total": 467659.92,
      "elementCount": 9,
      "elementIds": [100026, 100027, 100028, 100031, 100032, 100035, 100036, 100039, 100040],
      "isAllowance": false
    },
    {
      "costItemCode": "B1010.60",
      "description": "Concrete beam",
      "unit": "CY",
      "quantity": 391.11,
      "unitRate": 966,
      "total": 389147.73,
      "elementCount": 160,
      "elementIds": [100441, 100442, 100443, 100444, 100445, 100446, 100447, 100448, 100449, 100450, 100451, 100452, 100453, 100454, 100455, 100456, 100457, 100458, 100459, 100460, 100461, 100462, 100463, 100464, 100465, 100466, 100467, 100468, 100469, 100470, 100471, 100472, 100473, 100474, 100475, 100476, 100477, 100478, 100479, 100480, 100481, 100482, 100483, 100484, 100485, 100486, 100487, 100488, 100489, 100490, 100491, 100492, 100493, 100494, 100495, 100496, 100497, 100498, 100499, 100500, 100501, 100502, 100503, 100504, 100505, 100506, 100507, 100508, 100509, 100510, 100511, 100512, 100513, 100514, 100515, 100516, 100517, 100518, 100519, 100520, 100521, 100522, 100523, 100524, 100525, 100526, 100527, 100528, 100529, 100530, 100531, 100532, 100533, 100534, 100535, 100536, 100537, 100538, 100539, 100540, 100541, 100542, 100543, 100544, 100545, 100546, 100547, 100548, 100549, 100550, 100551, 100552, 100553, 100554, 100555, 100556, 100557, 100558, 100559, 100560, 100561, 100562, 100563, 100564, 100565, 100566, 100567, 100568, 100569, 100570, 100571, 100572, 100573, 100574, 100575, 100576, 100577, 100578, 100579, 100580, 100581, 100582, 100583, 100584, 100585, 100586, 100587, 100588, 100589, 100590, 100591, 100592, 100593, 100594, 100595, 100596, 100597, 100598, 100599, 100600],
      "isAllowance": false
    },
    {
      "costItemCode": "B2010.40",
      "description": "Exterior wall, metal panel on studs",
      "unit": "SF",
      "quantity": 9240,
      "unitRate": 38.64,
      "total": 374885.28,
      "elementCount": 6,
      "elementIds": [100029, 100030, 100033, 100034, 100037, 100038],
      "isAllowance": false
    }
  ],
  "unpriced": [
    {
      "category": "OST_Walls",
      "familyName": "Basic Wall",
      "typeName": "SIP Panel 6in",
      "count": 3,
      "elementIds": [100169, 100170, 100171]
    }
  ],
  "warnings": [],
  "lastChange": {
    "description": "Snapshot of Demo Building.rvt (613 elements)",
    "deltaCost": 9558684.2,
    "at": "2026-10-25T14:32:08Z"
  }
}

/** A copy with a new revision and change, for live-update tests. */
export function nextEstimate(base: EstimateDto, revision: number, deltaCost: number, description = 'Added interior partition on Level 2'): EstimateDto {
  return {
    ...base,
    revision,
    totalCost: Math.round((base.totalCost + deltaCost) * 100) / 100,
    lastChange: { description, deltaCost, at: new Date(Date.parse(base.computedAt) + revision * 1000).toISOString() },
  }
}
